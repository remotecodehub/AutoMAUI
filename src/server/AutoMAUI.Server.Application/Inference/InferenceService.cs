using System.Text;
using System.Text.Json;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Inference.Ports;

namespace AutoMAUI.Server.Application.Inference;

/// <summary>
/// Coordinates inference provider status, idempotent single-flight warm-up, concurrency bounds, timeouts, and untrusted output validation.
/// </summary>
public sealed class InferenceService : IInferenceService, IDisposable
{
    /// <summary>
    /// The underlying inference provider adapter.
    /// </summary>
    private readonly IInferenceProvider _provider;

    /// <summary>
    /// The configured inference limits and timeouts.
    /// </summary>
    private readonly InferenceOptions _options;

    /// <summary>
    /// The time provider supplying UTC timestamps.
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Lock synchronizing single-flight warm-up state.
    /// </summary>
    private readonly Lock _warmUpLock = new();

    /// <summary>
    /// Semaphore enforcing maximum concurrent structured generation requests.
    /// </summary>
    private readonly SemaphoreSlim _generationGate;

    /// <summary>
    /// Currently running shared warm-up task, if any.
    /// </summary>
    private Task<InferenceProviderStatus>? _inFlightWarmUp;

    /// <summary>
    /// Initializes a new instance of the <see cref="InferenceService"/> class.
    /// </summary>
    /// <param name="provider">The configured inference provider.</param>
    /// <param name="options">The validated inference options.</param>
    /// <param name="timeProvider">The time provider supplying UTC timestamps.</param>
    public InferenceService(
        IInferenceProvider provider,
        InferenceOptions options,
        TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _provider = provider;
        _options = options;
        _timeProvider = timeProvider;
        _generationGate = new SemaphoreSlim(options.MaxConcurrentRequests, options.MaxConcurrentRequests);
    }

    /// <summary>
    /// Retrieves the current inference provider status without triggering model loading.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the query.</param>
    /// <returns>The current <see cref="InferenceProviderStatus"/>.</returns>
    public Task<InferenceProviderStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        return _provider.GetStatusAsync(cancellationToken);
    }

    /// <summary>
    /// Requests asynchronous, idempotent warm-up of the configured inference provider.
    /// Concurrent callers share a single in-flight warm-up operation without starting duplicate loads.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels waiting for warm-up.</param>
    /// <returns>The resulting <see cref="InferenceProviderStatus"/>.</returns>
    public async Task<InferenceProviderStatus> WarmUpAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var current = await _provider.GetStatusAsync(cancellationToken);
        if (current.State == InferenceProviderState.Ready || !current.Capabilities.SupportsWarmUp)
        {
            return current;
        }

        Task<InferenceProviderStatus> warmUpTask;
        lock (_warmUpLock)
        {
            if (_inFlightWarmUp is null || _inFlightWarmUp.IsCompleted)
            {
                _inFlightWarmUp = ExecuteBoundedWarmUpAsync();
            }

            warmUpTask = _inFlightWarmUp;
        }

        return await warmUpTask.WaitAsync(cancellationToken);
    }

    /// <summary>
    /// Initiates asynchronous, idempotent, best-effort warm-up and returns promptly with an in-progress or current status snapshot
    /// without blocking caller startup.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the initial status check.</param>
    /// <returns>The prompt <see cref="InferenceProviderStatus"/> snapshot.</returns>
    public async Task<InferenceProviderStatus> StartWarmUpAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var current = await _provider.GetStatusAsync(cancellationToken);
        if (current.State == InferenceProviderState.Ready || !current.Capabilities.SupportsWarmUp)
        {
            return current;
        }

        Task<InferenceProviderStatus> warmUpTask;
        lock (_warmUpLock)
        {
            if (_inFlightWarmUp is null || _inFlightWarmUp.IsCompleted)
            {
                _inFlightWarmUp = ExecuteBoundedWarmUpAsync();
            }

            warmUpTask = _inFlightWarmUp;
        }

        if (warmUpTask.IsCompleted)
        {
            return await warmUpTask;
        }

        var snapshot = await _provider.GetStatusAsync(cancellationToken);
        if (snapshot.State is InferenceProviderState.Starting or InferenceProviderState.LoadingModel or InferenceProviderState.Ready)
        {
            return snapshot;
        }

        return new InferenceProviderStatus(
            snapshot.ProviderName,
            InferenceProviderState.Starting,
            snapshot.ModelId,
            snapshot.Capabilities,
            _timeProvider.GetUtcNow(),
            "Inference warm-up has been accepted and is starting.");
    }

    /// <summary>
    /// Validates request bounds, enforces concurrency and timeout limits, invokes the provider, and validates structured JSON output.
    /// </summary>
    /// <param name="request">The structured generation request.</param>
    /// <param name="cancellationToken">A token that cancels the generation request.</param>
    /// <returns>A validated <see cref="StructuredGenerationResult"/>.</returns>
    public async Task<StructuredGenerationResult> GenerateStructuredAsync(
        StructuredGenerationRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var validationFailure = ValidateRequest(request);
        if (validationFailure is not null)
        {
            return validationFailure;
        }

        using var timeoutSource = new CancellationTokenSource(TimeSpan.FromSeconds(_options.RequestTimeoutSeconds));
        using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);

        try
        {
            await _generationGate.WaitAsync(linkedSource.Token);
        }
        catch (OperationCanceledException) when (timeoutSource.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return StructuredGenerationResult.Failure(
                InferenceErrorKind.Timeout,
                "Inference request timed out while waiting for an available execution slot.");
        }
        catch (OperationCanceledException)
        {
            return StructuredGenerationResult.Failure(
                InferenceErrorKind.Canceled,
                "Inference request was canceled.");
        }

        try
        {
            var rawResult = await _provider.GenerateStructuredAsync(request, linkedSource.Token);
            if (!rawResult.IsSuccess)
            {
                return rawResult;
            }

            return ValidateStructuredOutput(request, rawResult);
        }
        catch (OperationCanceledException) when (timeoutSource.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return StructuredGenerationResult.Failure(
                InferenceErrorKind.Timeout,
                $"Inference request timed out after {_options.RequestTimeoutSeconds} second(s).");
        }
        catch (OperationCanceledException)
        {
            return StructuredGenerationResult.Failure(
                InferenceErrorKind.Canceled,
                "Inference request was canceled.");
        }
        catch (Exception)
        {
            return StructuredGenerationResult.Failure(
                InferenceErrorKind.ProviderFailure,
                "Inference provider encountered an unexpected failure.");
        }
        finally
        {
            _generationGate.Release();
        }
    }

    /// <summary>
    /// Releases the internal concurrency semaphore.
    /// </summary>
    public void Dispose()
    {
        _generationGate.Dispose();
    }

    /// <summary>
    /// Runs provider warm-up bounded by <see cref="InferenceOptions.WarmUpTimeoutSeconds"/> and clears the shared slot upon completion.
    /// </summary>
    /// <returns>The resulting <see cref="InferenceProviderStatus"/>.</returns>
    private async Task<InferenceProviderStatus> ExecuteBoundedWarmUpAsync()
    {
        using var timeoutSource = new CancellationTokenSource(TimeSpan.FromSeconds(_options.WarmUpTimeoutSeconds));

        try
        {
            return await _provider.WarmUpAsync(timeoutSource.Token);
        }
        catch (OperationCanceledException)
        {
            return new InferenceProviderStatus(
                _provider.ProviderName,
                InferenceProviderState.Failed,
                _options.ModelId,
                _provider.Capabilities,
                _timeProvider.GetUtcNow(),
                $"Inference warm-up timed out after {_options.WarmUpTimeoutSeconds} second(s).");
        }
        catch (Exception)
        {
            return new InferenceProviderStatus(
                _provider.ProviderName,
                InferenceProviderState.Failed,
                _options.ModelId,
                _provider.Capabilities,
                _timeProvider.GetUtcNow(),
                "Inference warm-up failed due to an unexpected provider error.");
        }
        finally
        {
            lock (_warmUpLock)
            {
                _inFlightWarmUp = null;
            }
        }
    }

    /// <summary>
    /// Validates prompt fields, schema identifier, and configured request size limits.
    /// </summary>
    /// <param name="request">The candidate generation request.</param>
    /// <returns>A validation failure result when invalid; otherwise <see langword="null"/>.</returns>
    private StructuredGenerationResult? ValidateRequest(StructuredGenerationRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.SystemPrompt))
        {
            return StructuredGenerationResult.Failure(
                InferenceErrorKind.Validation,
                "System prompt is required for structured generation.");
        }

        if (string.IsNullOrWhiteSpace(request.UserPrompt))
        {
            return StructuredGenerationResult.Failure(
                InferenceErrorKind.Validation,
                "User prompt is required for structured generation.");
        }

        if (string.IsNullOrWhiteSpace(request.SchemaName))
        {
            return StructuredGenerationResult.Failure(
                InferenceErrorKind.Validation,
                "Schema name is required for structured generation.");
        }

        var combinedLength = request.SystemPrompt.Length + request.UserPrompt.Length;
        if (combinedLength > _options.MaxRequestCharacters)
        {
            return StructuredGenerationResult.Failure(
                InferenceErrorKind.Validation,
                $"Prompt content exceeds the maximum allowed length of {_options.MaxRequestCharacters} characters.");
        }

        if (request.MaxOutputCharacters.HasValue && request.MaxOutputCharacters.Value < 1)
        {
            return StructuredGenerationResult.Failure(
                InferenceErrorKind.Validation,
                "MaxOutputCharacters must be greater than or equal to 1.");
        }

        return null;
    }

    /// <summary>
    /// Validates untrusted provider output for size bounds, valid JSON object structure, and required top-level properties.
    /// </summary>
    /// <param name="request">The originating structured generation request.</param>
    /// <param name="rawResult">The raw provider result.</param>
    /// <returns>A validated success or failure <see cref="StructuredGenerationResult"/>.</returns>
    private StructuredGenerationResult ValidateStructuredOutput(
        StructuredGenerationRequest request,
        StructuredGenerationResult rawResult)
    {
        var content = rawResult.RawJson;
        if (string.IsNullOrWhiteSpace(content))
        {
            return StructuredGenerationResult.Failure(
                InferenceErrorKind.InvalidResponse,
                "Inference provider returned an empty structured response.");
        }

        if (Encoding.UTF8.GetByteCount(content) > _options.MaxResponseBytes)
        {
            return StructuredGenerationResult.Failure(
                InferenceErrorKind.ResponseTooLarge,
                $"Inference response exceeded the maximum allowed size of {_options.MaxResponseBytes} bytes.");
        }

        if (request.MaxOutputCharacters.HasValue && content.Length > request.MaxOutputCharacters.Value)
        {
            return StructuredGenerationResult.Failure(
                InferenceErrorKind.ResponseTooLarge,
                $"Inference response exceeded the requested limit of {request.MaxOutputCharacters.Value} characters.");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(content);
        }
        catch (JsonException)
        {
            return StructuredGenerationResult.Failure(
                InferenceErrorKind.InvalidResponse,
                "Inference provider returned malformed JSON.");
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return StructuredGenerationResult.Failure(
                    InferenceErrorKind.InvalidResponse,
                    "Inference provider must return a JSON object for structured generation.");
            }

            if (request.RequiredJsonProperties is not null)
            {
                foreach (var requiredProperty in request.RequiredJsonProperties)
                {
                    if (!document.RootElement.TryGetProperty(requiredProperty, out _))
                    {
                        return StructuredGenerationResult.Failure(
                            InferenceErrorKind.InvalidResponse,
                            $"Structured inference response is missing required property '{requiredProperty}'.");
                    }
                }
            }
        }

        return StructuredGenerationResult.Success(content, rawResult.ModelId);
    }
}
