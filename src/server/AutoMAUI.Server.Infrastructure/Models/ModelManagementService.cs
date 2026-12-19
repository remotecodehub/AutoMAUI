using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Infrastructure.Models;

/// <summary>
/// Manages GGUF model configuration, local discovery, authenticated Hugging Face downloads,
/// atomic file verification, and thread-safe progress tracking on the server.
/// </summary>
/// <param name="httpClientFactory">The HTTP client factory used for bounded Hugging Face downloads.</param>
/// <param name="storageOptions">The configured local model storage options.</param>
/// <param name="provisioningOptions">The provisioning options supplying shared Hugging Face token fallback.</param>
/// <param name="timeProvider">The time provider supplying UTC timestamps.</param>
/// <param name="logger">The structured logger for secret-free model operations.</param>
internal sealed partial class ModelManagementService(
    IHttpClientFactory httpClientFactory,
    IOptionsMonitor<ModelStorageOptions> storageOptions,
    IOptionsMonitor<ProvisioningOptions> provisioningOptions,
    TimeProvider timeProvider,
    ILogger<ModelManagementService> logger) : IModelManagementService, IDisposable
{
    /// <summary>Named <see cref="HttpClient"/> used for Hugging Face model downloads.</summary>
    internal const string HttpClientName = "AutoMAUI.ModelDownload";

    /// <summary>Synchronization lock protecting mutable runtime state and active download tracking.</summary>
    private readonly Lock _syncLock = new();

    /// <summary>Runtime override for repository identifier.</summary>
    private string? _repositoryIdOverride;

    /// <summary>Runtime override for filename.</summary>
    private string? _filenameOverride;

    /// <summary>Runtime override for repository revision.</summary>
    private string? _revisionOverride;

    /// <summary>Runtime override for explicit local model path.</summary>
    private string? _localPathOverride;

    /// <summary>In-memory Hugging Face authentication token override (never logged or returned).</summary>
    private string? _huggingFaceTokenOverride;

    /// <summary>Tracks whether a download is currently running.</summary>
    private bool _isDownloading;

    /// <summary>Tracks the latest terminal or active download state.</summary>
    private ModelDownloadState _lastDownloadState = ModelDownloadState.NotConfigured;

    /// <summary>Tracks bytes downloaded in the active or most recent transfer.</summary>
    private long _bytesDownloaded;

    /// <summary>Tracks total expected bytes reported by the remote server, when available.</summary>
    private long? _totalBytes;

    /// <summary>Tracks the start timestamp of the active or latest download.</summary>
    private DateTimeOffset? _startedAtUtc;

    /// <summary>Tracks the completion timestamp of the latest download.</summary>
    private DateTimeOffset? _completedAtUtc;

    /// <summary>Tracks the latest safe status or error message.</summary>
    private string? _lastSafeMessage;

    /// <summary>Cancellation token source for an active download.</summary>
    private CancellationTokenSource? _activeDownloadCts;

    /// <summary>Active background download task, if any.</summary>
    private Task? _activeDownloadTask;

    /// <inheritdoc />
    public Task<ModelStatusSnapshot> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(BuildSnapshot());
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<LocalModelFileInfo>> DiscoverLocalModelsAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var options = storageOptions.CurrentValue;
        var modelsDir = ResolveModelsDirectory(options);
        if (!Directory.Exists(modelsDir))
        {
            return Task.FromResult<IReadOnlyList<LocalModelFileInfo>>([]);
        }

        var results = new List<LocalModelFileInfo>();
        foreach (var filePath in Directory.EnumerateFiles(modelsDir, "*.gguf", SearchOption.TopDirectoryOnly))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var info = new FileInfo(filePath);
                if (!info.Exists)
                {
                    continue;
                }

                results.Add(new LocalModelFileInfo(
                    info.Name,
                    info.FullName,
                    info.Length,
                    new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero),
                    info.Length >= options.MinimumValidFileSizeBytes));
            }
            catch (IOException)
            {
            }
        }

        results.Sort(static (a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Filename, b.Filename));
        return Task.FromResult<IReadOnlyList<LocalModelFileInfo>>(results);
    }

    /// <inheritdoc />
    public Task<ModelOperationResult> ConfigureAsync(
        ModelConfigurationRequest request,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (request is null)
        {
            return Task.FromResult(ModelOperationResult.ValidationFailure(
                new Dictionary<string, string[]> { ["request"] = ["Model configuration request body is required."] }));
        }

        var errors = ValidateConfiguration(request.RepositoryId, request.Filename, request.Revision, request.LocalPath, requireSource: true);
        if (errors.Count > 0)
        {
            return Task.FromResult(ModelOperationResult.ValidationFailure(errors));
        }

        lock (_syncLock)
        {
            if (_isDownloading)
            {
                return Task.FromResult(ModelOperationResult.Conflict(
                    BuildSnapshotUnsafe(),
                    "Cannot change model configuration while a download is in progress."));
            }

            _repositoryIdOverride = NormalizeOptional(request.RepositoryId);
            _filenameOverride = NormalizeOptional(request.Filename);
            _revisionOverride = NormalizeOptional(request.Revision) ?? "main";
            _localPathOverride = NormalizeOptional(request.LocalPath);

            if (request.HuggingFaceToken is not null)
            {
                _huggingFaceTokenOverride = string.IsNullOrWhiteSpace(request.HuggingFaceToken)
                    ? null
                    : request.HuggingFaceToken.Trim();
            }

            _lastDownloadState = ModelDownloadState.Configured;
            _bytesDownloaded = 0;
            _totalBytes = null;
            _startedAtUtc = null;
            _completedAtUtc = null;
            _lastSafeMessage = "Model configuration updated.";
        }

        logger.LogInformation(
            "Updated model configuration: repo={RepositoryId}, filename={Filename}, revision={Revision}, tokenConfigured={HasToken}.",
            _repositoryIdOverride ?? "(local-only)",
            _filenameOverride ?? "(local-only)",
            _revisionOverride ?? "main",
            HasEffectiveToken());

        return Task.FromResult(ModelOperationResult.Success(BuildSnapshot()));
    }

    /// <inheritdoc />
    public async Task<ModelOperationResult> StartDownloadAsync(
        ModelDownloadRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        request ??= new ModelDownloadRequest();

        var effectiveRepo = NormalizeOptional(request.RepositoryId) ?? GetEffectiveRepositoryId();
        var effectiveFilename = NormalizeOptional(request.Filename) ?? GetEffectiveFilename();
        var effectiveRevision = NormalizeOptional(request.Revision) ?? GetEffectiveRevision();
        var effectiveLocalPath = GetEffectiveLocalPath();

        var validationErrors = ValidateConfiguration(
            effectiveRepo,
            effectiveFilename,
            effectiveRevision,
            effectiveLocalPath,
            requireSource: true);

        if (validationErrors.Count > 0)
        {
            return ModelOperationResult.ValidationFailure(validationErrors);
        }

        var options = storageOptions.CurrentValue;
        var targetPath = ResolveTargetPath(options, effectiveLocalPath, effectiveFilename);
        if (string.IsNullOrWhiteSpace(targetPath))
        {
            return ModelOperationResult.ValidationFailure(
                new Dictionary<string, string[]> { ["filename"] = ["Either a local model path or a GGUF filename must be configured."] });
        }

        // Reuse valid cached local model when present and ForceRedownload is false.
        if (!request.ForceRedownload && IsValidModelFile(targetPath, options.MinimumValidFileSizeBytes, out var existingSize))
        {
            lock (_syncLock)
            {
                if (_isDownloading)
                {
                    return ModelOperationResult.Conflict(
                        BuildSnapshotUnsafe(),
                        "A model download is already in progress.");
                }

                _repositoryIdOverride = effectiveRepo;
                _filenameOverride = effectiveFilename;
                _revisionOverride = effectiveRevision;
                _lastDownloadState = ModelDownloadState.Available;
                _bytesDownloaded = existingSize;
                _totalBytes = existingSize;
                _completedAtUtc = timeProvider.GetUtcNow();
                _lastSafeMessage = $"Reusing validated local GGUF model ({existingSize} bytes).";
            }

            return ModelOperationResult.Success(BuildSnapshot());
        }

        if (string.IsNullOrWhiteSpace(effectiveRepo) || string.IsNullOrWhiteSpace(effectiveFilename))
        {
            return ModelOperationResult.ValidationFailure(
                new Dictionary<string, string[]>
                {
                    ["repositoryId"] = ["Local model file was not found and Hugging Face repositoryId/filename are not configured."]
                });
        }

        CancellationTokenSource downloadCts;
        Task downloadTask;

        lock (_syncLock)
        {
            if (_isDownloading)
            {
                return ModelOperationResult.Conflict(
                    BuildSnapshotUnsafe(),
                    "A model download is already in progress.");
            }

            _repositoryIdOverride = effectiveRepo;
            _filenameOverride = effectiveFilename;
            _revisionOverride = effectiveRevision;
            _isDownloading = true;
            _lastDownloadState = ModelDownloadState.Downloading;
            _bytesDownloaded = 0;
            _totalBytes = null;
            _startedAtUtc = timeProvider.GetUtcNow();
            _completedAtUtc = null;
            _lastSafeMessage = $"Downloading '{effectiveRepo}/{effectiveFilename}' (revision '{effectiveRevision}').";

            downloadCts = new CancellationTokenSource(TimeSpan.FromSeconds(options.DownloadTimeoutSeconds));
            _activeDownloadCts = downloadCts;

            downloadTask = ExecuteDownloadAsync(
                effectiveRepo,
                effectiveFilename,
                effectiveRevision,
                targetPath,
                options,
                GetEffectiveToken(),
                downloadCts);

            _activeDownloadTask = downloadTask;
        }

        if (request.Wait)
        {
            await downloadTask.WaitAsync(cancellationToken);
        }

        return ModelOperationResult.Success(BuildSnapshot());
    }

    /// <inheritdoc />
    public async Task<ModelOperationResult> CancelDownloadAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        CancellationTokenSource? ctsToCancel;
        Task? activeTask;

        lock (_syncLock)
        {
            ctsToCancel = _activeDownloadCts;
            activeTask = _activeDownloadTask;
        }

        if (ctsToCancel is not null)
        {
            try
            {
                await ctsToCancel.CancelAsync();
            }
            catch (ObjectDisposedException)
            {
            }
        }

        if (activeTask is not null)
        {
            try
            {
                await activeTask.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
            }
            catch (OperationCanceledException)
            {
            }
            catch (TimeoutException)
            {
            }
        }

        return ModelOperationResult.Success(BuildSnapshot());
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_syncLock)
        {
            _activeDownloadCts?.Cancel();
            _activeDownloadCts?.Dispose();
            _activeDownloadCts = null;
        }
    }

    /// <summary>
    /// Streams the remote Hugging Face GGUF artifact to an atomic temporary file, validates its size, and moves it into place.
    /// </summary>
    private async Task ExecuteDownloadAsync(
        string repositoryId,
        string filename,
        string revision,
        string targetPath,
        ModelStorageOptions options,
        string? huggingFaceToken,
        CancellationTokenSource downloadCts)
    {
        var tempPath = $"{targetPath}.part.{Guid.NewGuid():N}";
        try
        {
            var directory = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var baseUrl = options.HuggingFaceBaseUrl.TrimEnd('/');
            var encodedRevision = Uri.EscapeDataString(revision);
            var encodedFilename = Uri.EscapeDataString(filename);
            var requestUri = $"{baseUrl}/{repositoryId}/resolve/{encodedRevision}/{encodedFilename}";

            using var httpRequest = new HttpRequestMessage(HttpMethod.Get, requestUri);
            if (!string.IsNullOrWhiteSpace(huggingFaceToken))
            {
                httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", huggingFaceToken);
            }

            var client = httpClientFactory.CreateClient(HttpClientName);
            using var response = await client.SendAsync(
                httpRequest,
                HttpCompletionOption.ResponseHeadersRead,
                downloadCts.Token);

            if (!response.IsSuccessStatusCode)
            {
                var statusCode = (int)response.StatusCode;
                var safeReason = statusCode is 401 or 403
                    ? $"Hugging Face authentication failed (HTTP {statusCode}). Verify HF_TOKEN and repository access."
                    : statusCode == 404
                        ? "Configured model artifact was not found on Hugging Face (HTTP 404). Verify repositoryId, filename, and revision."
                        : $"Hugging Face download failed with HTTP {statusCode}.";

                MarkDownloadFailed(safeReason);
                return;
            }

            var totalBytes = response.Content.Headers.ContentLength;
            lock (_syncLock)
            {
                _totalBytes = totalBytes;
            }

            await using (var remoteStream = await response.Content.ReadAsStreamAsync(downloadCts.Token))
            await using (var fileStream = new FileStream(
                tempPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 81_920,
                useAsync: true))
            {
                var buffer = new byte[81_920];
                long downloaded = 0;

                while (true)
                {
                    var bytesRead = await remoteStream.ReadAsync(buffer, downloadCts.Token);
                    if (bytesRead == 0)
                    {
                        break;
                    }

                    await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), downloadCts.Token);
                    downloaded += bytesRead;

                    lock (_syncLock)
                    {
                        _bytesDownloaded = downloaded;
                    }
                }

                await fileStream.FlushAsync(downloadCts.Token);
            }

            var downloadedInfo = new FileInfo(tempPath);
            if (!downloadedInfo.Exists || downloadedInfo.Length < options.MinimumValidFileSizeBytes)
            {
                var actualSize = downloadedInfo.Exists ? downloadedInfo.Length : 0;
                MarkDownloadFailed(
                    $"Downloaded artifact is unexpectedly small ({actualSize} bytes; minimum {options.MinimumValidFileSizeBytes} bytes). Verify Hugging Face credentials and filename.");
                return;
            }

            File.Move(tempPath, targetPath, overwrite: true);

            lock (_syncLock)
            {
                _isDownloading = false;
                _lastDownloadState = ModelDownloadState.Available;
                _bytesDownloaded = downloadedInfo.Length;
                _totalBytes = downloadedInfo.Length;
                _completedAtUtc = timeProvider.GetUtcNow();
                _lastSafeMessage = $"Model downloaded and verified ({downloadedInfo.Length} bytes).";
            }

            logger.LogInformation(
                "Model download completed: repo={RepositoryId}, filename={Filename}, bytes={Bytes}.",
                repositoryId,
                filename,
                downloadedInfo.Length);
        }
        catch (OperationCanceledException)
        {
            lock (_syncLock)
            {
                _isDownloading = false;
                _lastDownloadState = ModelDownloadState.Canceled;
                _completedAtUtc = timeProvider.GetUtcNow();
                _lastSafeMessage = "Model download was canceled or timed out.";
            }

            logger.LogInformation("Model download canceled for repo={RepositoryId}, filename={Filename}.", repositoryId, filename);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Model download failed for repo={RepositoryId}, filename={Filename}.", repositoryId, filename);
            MarkDownloadFailed("Model download failed due to a network or storage error.");
        }
        finally
        {
            TryDeleteFile(tempPath);

            lock (_syncLock)
            {
                if (ReferenceEquals(_activeDownloadCts, downloadCts))
                {
                    _activeDownloadCts = null;
                    _activeDownloadTask = null;
                }
            }

            downloadCts.Dispose();
        }
    }

    /// <summary>
    /// Marks the active download as failed with a safe, secret-free diagnostic message.
    /// </summary>
    private void MarkDownloadFailed(string safeMessage)
    {
        lock (_syncLock)
        {
            _isDownloading = false;
            _lastDownloadState = ModelDownloadState.Failed;
            _completedAtUtc = timeProvider.GetUtcNow();
            _lastSafeMessage = safeMessage;
        }
    }

    /// <summary>
    /// Builds a thread-safe snapshot of current model configuration, availability, and progress.
    /// </summary>
    private ModelStatusSnapshot BuildSnapshot()
    {
        lock (_syncLock)
        {
            return BuildSnapshotUnsafe();
        }
    }

    /// <summary>
    /// Builds a status snapshot while the caller holds <see cref="_syncLock"/>.
    /// </summary>
    private ModelStatusSnapshot BuildSnapshotUnsafe()
    {
        var options = storageOptions.CurrentValue;
        var modelsDir = ResolveModelsDirectory(options);
        var repoId = GetEffectiveRepositoryId();
        var filename = GetEffectiveFilename();
        var revision = GetEffectiveRevision();
        var localPath = GetEffectiveLocalPath();
        var resolvedPath = ResolveTargetPath(options, localPath, filename);

        var isConfigured = !string.IsNullOrWhiteSpace(localPath) ||
                           (!string.IsNullOrWhiteSpace(repoId) && !string.IsNullOrWhiteSpace(filename));

        long fileSizeBytes = 0;
        var isAvailable = !string.IsNullOrWhiteSpace(resolvedPath) &&
                          IsValidModelFile(resolvedPath, options.MinimumValidFileSizeBytes, out fileSizeBytes);

        ModelDownloadState state;
        string safeMessage;

        if (_isDownloading)
        {
            state = ModelDownloadState.Downloading;
            safeMessage = _lastSafeMessage ?? "Model download is in progress.";
        }
        else if (isAvailable)
        {
            state = ModelDownloadState.Available;
            safeMessage = _lastSafeMessage ?? $"Validated local GGUF model is available ({fileSizeBytes} bytes).";
        }
        else if (!isConfigured)
        {
            state = ModelDownloadState.NotConfigured;
            safeMessage = "No GGUF model source or local model path is configured.";
        }
        else if (_lastDownloadState is ModelDownloadState.Failed or ModelDownloadState.Canceled)
        {
            state = _lastDownloadState;
            safeMessage = _lastSafeMessage ?? "Model download did not complete.";
        }
        else
        {
            state = ModelDownloadState.Configured;
            safeMessage = "Model source is configured, but the GGUF file is not yet downloaded locally.";
        }

        double? progressPercent = null;
        if (_totalBytes is > 0)
        {
            progressPercent = Math.Round(Math.Clamp((double)_bytesDownloaded / _totalBytes.Value * 100.0, 0.0, 100.0), 2);
        }
        else if (state == ModelDownloadState.Available)
        {
            progressPercent = 100.0;
        }

        return new ModelStatusSnapshot(
            State: state,
            RepositoryId: repoId,
            Filename: filename,
            Revision: revision,
            ModelsDirectory: modelsDir,
            ResolvedFilePath: resolvedPath,
            IsConfigured: isConfigured,
            IsAvailable: isAvailable,
            FileSizeBytes: isAvailable ? fileSizeBytes : null,
            BytesDownloaded: _bytesDownloaded,
            TotalBytes: _totalBytes,
            ProgressPercent: progressPercent,
            HasHuggingFaceToken: HasEffectiveToken(),
            StartedAtUtc: _startedAtUtc,
            CompletedAtUtc: _completedAtUtc,
            UpdatedAtUtc: timeProvider.GetUtcNow(),
            SafeMessage: safeMessage);
    }

    /// <summary>
    /// Validates repository identifier, filename, revision, and optional local path inputs.
    /// </summary>
    private static Dictionary<string, string[]> ValidateConfiguration(
        string? repositoryId,
        string? filename,
        string? revision,
        string? localPath,
        bool requireSource)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var normalizedRepo = NormalizeOptional(repositoryId);
        var normalizedFilename = NormalizeOptional(filename);
        var normalizedRevision = NormalizeOptional(revision);
        var normalizedLocalPath = NormalizeOptional(localPath);

        if (requireSource &&
            string.IsNullOrWhiteSpace(normalizedLocalPath) &&
            (string.IsNullOrWhiteSpace(normalizedRepo) || string.IsNullOrWhiteSpace(normalizedFilename)))
        {
            errors["repositoryId"] = ["Provide either a localPath or both repositoryId and filename."];
        }

        if (!string.IsNullOrWhiteSpace(normalizedRepo) && !SafeRepoIdRegex().IsMatch(normalizedRepo))
        {
            errors["repositoryId"] = ["RepositoryId must be a valid Hugging Face 'owner/repo' identifier."];
        }

        if (!string.IsNullOrWhiteSpace(normalizedFilename))
        {
            if (normalizedFilename.Contains("..", StringComparison.Ordinal) ||
                normalizedFilename.Contains('/', StringComparison.Ordinal) ||
                normalizedFilename.Contains('\\', StringComparison.Ordinal) ||
                !normalizedFilename.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase))
            {
                errors["filename"] = ["Filename must be a single .gguf file name without directory separators or path traversal."];
            }
        }

        if (!string.IsNullOrWhiteSpace(normalizedRevision) && !SafeRevisionRegex().IsMatch(normalizedRevision))
        {
            errors["revision"] = ["Revision contains unsupported characters."];
        }

        if (!string.IsNullOrWhiteSpace(normalizedLocalPath))
        {
            if (normalizedLocalPath.Contains("..", StringComparison.Ordinal) ||
                !normalizedLocalPath.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase))
            {
                errors["localPath"] = ["LocalPath must point to a .gguf file without path traversal segments."];
            }
        }

        return errors;
    }

    /// <summary>Resolves the effective repository identifier from runtime override or options.</summary>
    private string? GetEffectiveRepositoryId() =>
        _repositoryIdOverride ?? NormalizeOptional(storageOptions.CurrentValue.RepositoryId);

    /// <summary>Resolves the effective GGUF filename from runtime override or options.</summary>
    private string? GetEffectiveFilename() =>
        _filenameOverride ?? NormalizeOptional(storageOptions.CurrentValue.Filename);

    /// <summary>Resolves the effective Hugging Face revision from runtime override or options.</summary>
    private string GetEffectiveRevision() =>
        _revisionOverride ?? NormalizeOptional(storageOptions.CurrentValue.Revision) ?? "main";

    /// <summary>Resolves the effective local model file path override.</summary>
    private string? GetEffectiveLocalPath() =>
        _localPathOverride ?? NormalizeOptional(storageOptions.CurrentValue.ModelPath);

    /// <summary>Resolves the effective Hugging Face token from in-memory override or provisioning options.</summary>
    private string? GetEffectiveToken() =>
        _huggingFaceTokenOverride ?? NormalizeOptional(provisioningOptions.CurrentValue.HuggingFaceToken);

    /// <summary>Returns whether any Hugging Face token is currently configured.</summary>
    private bool HasEffectiveToken() => !string.IsNullOrWhiteSpace(GetEffectiveToken());

    /// <summary>Resolves the local models directory path.</summary>
    private static string ResolveModelsDirectory(ModelStorageOptions options) =>
        string.IsNullOrWhiteSpace(options.ModelsDirectory) ? "/models" : options.ModelsDirectory.Trim();

    /// <summary>Resolves the target file path for the active model configuration.</summary>
    private static string? ResolveTargetPath(ModelStorageOptions options, string? localPath, string? filename)
    {
        if (!string.IsNullOrWhiteSpace(localPath))
        {
            return localPath;
        }

        if (!string.IsNullOrWhiteSpace(filename))
        {
            return Path.Combine(ResolveModelsDirectory(options), filename);
        }

        return null;
    }

    /// <summary>Checks whether the specified file exists and meets the minimum valid GGUF byte threshold.</summary>
    private static bool IsValidModelFile(string filePath, long minimumBytes, out long sizeBytes)
    {
        sizeBytes = 0;
        try
        {
            var info = new FileInfo(filePath);
            if (info.Exists && info.Length >= minimumBytes)
            {
                sizeBytes = info.Length;
                return true;
            }
        }
        catch (IOException)
        {
        }

        return false;
    }

    /// <summary>Trims an optional string and returns <see langword="null"/> when empty or whitespace.</summary>
    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Best-effort deletion of a temporary partial file.</summary>
    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
        }
    }

    /// <summary>Regex matching safe Hugging Face <c>owner/repo</c> identifiers.</summary>
    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,95}/[A-Za-z0-9][A-Za-z0-9._-]{0,95}$", RegexOptions.CultureInvariant)]
    private static partial Regex SafeRepoIdRegex();

    /// <summary>Regex matching safe Hugging Face branch, tag, or commit revision names.</summary>
    [GeneratedRegex(@"^[A-Za-z0-9._/-]{1,128}$", RegexOptions.CultureInvariant)]
    private static partial Regex SafeRevisionRegex();
}
