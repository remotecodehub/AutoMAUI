using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Inference;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Verifies application-level lifecycle, single-flight warm-up, concurrency limits, timeouts, and output validation in <see cref="InferenceService"/>.
/// </summary>
public sealed class InferenceServiceTests
{
    /// <summary>
    /// Ensures reading status does not trigger warm-up or model loading.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task GetStatusAsync_DoesNotTriggerWarmUp()
    {
        var fake = new FakeInferenceProvider();
        using var service = new InferenceService(fake, new InferenceOptions(), TimeProvider.System);

        var status = await service.GetStatusAsync();

        Assert.Equal(InferenceProviderState.Stopped, status.State);
        Assert.Equal(0, fake.WarmUpCallCount);
    }

    /// <summary>
    /// Ensures warm-up is idempotent once Ready and concurrent warm-up calls share a single in-flight load.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task WarmUpAsync_DeduplicatesConcurrentRequestsAndIsIdempotent()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fake = new FakeInferenceProvider
        {
            WarmUpHandler = async ct =>
            {
                await gate.Task.WaitAsync(ct);
                return new InferenceProviderStatus(
                    "Fake",
                    InferenceProviderState.Ready,
                    "fake-gguf-7b",
                    new InferenceProviderCapabilities(true, true, true),
                    DateTimeOffset.UtcNow,
                    "Ready");
            }
        };

        using var service = new InferenceService(fake, new InferenceOptions(), TimeProvider.System);

        var t1 = service.WarmUpAsync();
        var t2 = service.WarmUpAsync();
        var t3 = service.WarmUpAsync();

        gate.SetResult();
        var results = await Task.WhenAll(t1, t2, t3);

        Assert.All(results, static status => Assert.Equal(InferenceProviderState.Ready, status.State));
        Assert.Equal(1, fake.WarmUpCallCount);

        var repeat = await service.WarmUpAsync();
        Assert.Equal(InferenceProviderState.Ready, repeat.State);
        Assert.Equal(1, fake.WarmUpCallCount);
    }

    /// <summary>
    /// Ensures warm-up enforces configured timeout and reports a safe Failed status.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task WarmUpAsync_WhenTimedOut_ReturnsFailedStatus()
    {
        var fake = new FakeInferenceProvider
        {
            WarmUpHandler = async ct =>
            {
                await Task.Delay(TimeSpan.FromSeconds(10), ct);
                return await Task.FromResult(new InferenceProviderStatus(
                    "Fake",
                    InferenceProviderState.Ready,
                    "fake-gguf-7b",
                    new InferenceProviderCapabilities(true, true, true),
                    DateTimeOffset.UtcNow,
                    null));
            }
        };

        using var service = new InferenceService(
            fake,
            new InferenceOptions { WarmUpTimeoutSeconds = 1 },
            TimeProvider.System);

        var status = await service.WarmUpAsync();

        Assert.Equal(InferenceProviderState.Failed, status.State);
        Assert.Contains("timed out", status.SafeMessage!, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Ensures structured generation validates request bounds and rejects malformed, non-object, missing-property, and oversized responses.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task GenerateStructuredAsync_ValidatesRequestAndUntrustedProviderResponses()
    {
        var fake = new FakeInferenceProvider();
        using var service = new InferenceService(
            fake,
            new InferenceOptions
            {
                MaxRequestCharacters = 100,
                MaxResponseBytes = 64
            },
            TimeProvider.System);

        var oversizedPrompt = await service.GenerateStructuredAsync(new StructuredGenerationRequest(
            "System",
            new string('a', 120),
            "test_schema"));
        Assert.False(oversizedPrompt.IsSuccess);
        Assert.Equal(InferenceErrorKind.Validation, oversizedPrompt.ErrorKind);

        fake.GenerationHandler = static (_, _) => Task.FromResult(
            StructuredGenerationResult.Success("{not-valid-json", "fake"));
        var malformed = await service.GenerateStructuredAsync(new StructuredGenerationRequest("Sys", "User", "schema"));
        Assert.Equal(InferenceErrorKind.InvalidResponse, malformed.ErrorKind);

        fake.GenerationHandler = static (_, _) => Task.FromResult(
            StructuredGenerationResult.Success("[1,2,3]", "fake"));
        var nonObject = await service.GenerateStructuredAsync(new StructuredGenerationRequest("Sys", "User", "schema"));
        Assert.Equal(InferenceErrorKind.InvalidResponse, nonObject.ErrorKind);

        fake.GenerationHandler = static (_, _) => Task.FromResult(
            StructuredGenerationResult.Success("""{"summary":"ok"}""", "fake"));
        var missingProp = await service.GenerateStructuredAsync(new StructuredGenerationRequest(
            "Sys",
            "User",
            "schema",
            RequiredJsonProperties: ["summary", "steps"]));
        Assert.Equal(InferenceErrorKind.InvalidResponse, missingProp.ErrorKind);

        fake.GenerationHandler = static (_, _) => Task.FromResult(
            StructuredGenerationResult.Success($$"""{"summary":"{{new string('x', 80)}}"}""", "fake"));
        var oversizedResponse = await service.GenerateStructuredAsync(new StructuredGenerationRequest("Sys", "User", "schema"));
        Assert.Equal(InferenceErrorKind.ResponseTooLarge, oversizedResponse.ErrorKind);

        fake.GenerationHandler = static (_, _) => Task.FromResult(
            StructuredGenerationResult.Success("""{"summary":"ok","steps":[]}""", "fake"));
        var valid = await service.GenerateStructuredAsync(new StructuredGenerationRequest(
            "Sys",
            "User",
            "schema",
            RequiredJsonProperties: ["summary", "steps"]));
        Assert.True(valid.IsSuccess);
        Assert.Equal("""{"summary":"ok","steps":[]}""", valid.RawJson);
    }

    /// <summary>
    /// Ensures generation enforces <see cref="InferenceOptions.MaxConcurrentRequests"/>, cancellation, and timeout.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task GenerateStructuredAsync_EnforcesConcurrencyLimitTimeoutAndCancellation()
    {
        var fake = new FakeInferenceProvider
        {
            GenerationHandler = async (_, ct) =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(150), ct);
                return StructuredGenerationResult.Success("""{"ok":true}""", "fake");
            }
        };

        using var service = new InferenceService(
            fake,
            new InferenceOptions
            {
                MaxConcurrentRequests = 1,
                RequestTimeoutSeconds = 5
            },
            TimeProvider.System);

        var request = new StructuredGenerationRequest("Sys", "User", "schema");
        var concurrentResults = await Task.WhenAll(
            service.GenerateStructuredAsync(request),
            service.GenerateStructuredAsync(request),
            service.GenerateStructuredAsync(request));

        Assert.All(concurrentResults, static result => Assert.True(result.IsSuccess));
        Assert.Equal(1, fake.MaxObservedConcurrency);

        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(20));
        var canceled = await service.GenerateStructuredAsync(request, cts.Token);
        Assert.False(canceled.IsSuccess);
        Assert.Equal(InferenceErrorKind.Canceled, canceled.ErrorKind);

        fake.GenerationHandler = async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(10), ct);
            return StructuredGenerationResult.Success("""{"ok":true}""", "fake");
        };

        using var shortTimeoutService = new InferenceService(
            fake,
            new InferenceOptions { RequestTimeoutSeconds = 1 },
            TimeProvider.System);

        var timedOut = await shortTimeoutService.GenerateStructuredAsync(request);
        Assert.False(timedOut.IsSuccess);
        Assert.Equal(InferenceErrorKind.Timeout, timedOut.ErrorKind);
    }
}
