using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Manifests.Contracts;
using AutoMAUI.Server.Application.Manifests.Ports;
using AutoMAUI.Server.Domain.Manifests;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Infrastructure.Manifests;

/// <summary>
/// Provides version-aware, cached access to the canonical public AutoMAUI <c>manifestValidation</c> contract,
/// supporting remote HTTPS acquisition with strict structural verification and deterministic embedded/local fallback.
/// </summary>
/// <param name="options">Configured manifest registry options.</param>
/// <param name="httpClientFactory">HTTP client factory used when remote schema fetch is enabled.</param>
/// <param name="timeProvider">Time provider used for cache expiration.</param>
/// <param name="logger">Structured logger for schema acquisition diagnostics.</param>
internal sealed class CachingManifestSchemaProvider(
    IOptions<ManifestRegistryOptions> options,
    IHttpClientFactory httpClientFactory,
    TimeProvider timeProvider,
    ILogger<CachingManifestSchemaProvider> logger) : IManifestSchemaProvider
{
    /// <summary>
    /// Named HTTP client used to fetch the canonical public manifest when remote fetching is enabled.
    /// </summary>
    internal const string HttpClientName = "AutoMauiPublicManifestClient";

    /// <summary>
    /// Embedded resource logical name for the canonical repository <c>manifest/automaui.manifest.json</c>.
    /// </summary>
    private const string EmbeddedResourceName = "AutoMAUI.Server.Infrastructure.Manifests.automaui.manifest.json";

    /// <summary>
    /// Concurrency gate protecting cache refresh operations.
    /// </summary>
    private readonly SemaphoreSlim _cacheLock = new(1, 1);

    /// <summary>
    /// Cached validated contract snapshot.
    /// </summary>
    private ManifestValidationContractSnapshot? _cachedSnapshot;

    /// <summary>
    /// UTC expiration timestamp for <see cref="_cachedSnapshot"/>.
    /// </summary>
    private DateTimeOffset _cacheExpiresAtUtc = DateTimeOffset.MinValue;

    /// <summary>
    /// Retrieves a validated <see cref="ManifestValidationContractSnapshot"/> from cache, remote public URL (when enabled),
    /// configured local fallback file, or the bundled canonical manifest resource.
    /// </summary>
    /// <param name="requestedSchemaVersion">Optional custom manifest schema version requested by the caller.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>The validated contract snapshot, or <see langword="null"/> if no valid source can be loaded.</returns>
    public async Task<ManifestValidationContractSnapshot?> GetContractAsync(
        string? requestedSchemaVersion = null,
        CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        var current = _cachedSnapshot;
        if (current is not null && now < _cacheExpiresAtUtc)
        {
            return current;
        }

        await _cacheLock.WaitAsync(cancellationToken);
        try
        {
            now = timeProvider.GetUtcNow();
            if (_cachedSnapshot is not null && now < _cacheExpiresAtUtc)
            {
                return _cachedSnapshot;
            }

            var settings = options.Value;
            ManifestValidationContractSnapshot? loaded = null;

            if (settings.EnableRemoteSchemaFetch)
            {
                loaded = await TryLoadRemoteAsync(settings, now, cancellationToken);
            }

            if (loaded is null && !string.IsNullOrWhiteSpace(settings.LocalFallbackManifestPath))
            {
                loaded = await TryLoadLocalFileAsync(settings.LocalFallbackManifestPath, settings.MaxPublicManifestBytes, now, cancellationToken);
            }

            loaded ??= TryLoadEmbeddedResource(now);

            if (loaded is not null)
            {
                _cachedSnapshot = loaded;
                _cacheExpiresAtUtc = now.AddMinutes(settings.SchemaCacheDurationMinutes);
            }

            return _cachedSnapshot;
        }
        finally
        {
            _cacheLock.Release();
        }
    }

    /// <summary>
    /// Attempts to fetch and structurally verify the canonical public root manifest over HTTPS.
    /// </summary>
    /// <param name="settings">The configured registry options.</param>
    /// <param name="now">The current UTC timestamp.</param>
    /// <param name="cancellationToken">A token that cancels the HTTP request.</param>
    /// <returns>A validated snapshot when remote retrieval succeeds; otherwise <see langword="null"/>.</returns>
    private async Task<ManifestValidationContractSnapshot?> TryLoadRemoteAsync(
        ManifestRegistryOptions settings,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(settings.PublicManifestUrl, UriKind.Absolute, out var uri) ||
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            logger.LogWarning("Public manifest URL is invalid or non-HTTPS; falling back to local canonical schema.");
            return null;
        }

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(settings.SchemaFetchTimeoutSeconds));

            var client = httpClientFactory.CreateClient(HttpClientName);
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "Remote public manifest fetch returned HTTP {StatusCode}; falling back to known compatible schema.",
                    (int)response.StatusCode);
                return null;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(timeoutCts.Token);
            var raw = await ReadBoundedUtf8Async(stream, settings.MaxPublicManifestBytes, timeoutCts.Token);
            if (raw is null)
            {
                logger.LogWarning("Remote public manifest exceeded maximum size limit of {MaxBytes} bytes.", settings.MaxPublicManifestBytes);
                return null;
            }

            var parsed = TryParseAndVerifyRootManifest(raw, "RemoteCached", now);
            if (parsed is null)
            {
                logger.LogWarning("Remote public manifest failed structural verification; falling back to known compatible schema.");
            }

            return parsed;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Remote public manifest fetch failed; falling back to known compatible schema.");
            return null;
        }
    }

    /// <summary>
    /// Attempts to load and verify a local fallback root manifest file.
    /// </summary>
    /// <param name="path">The filesystem path to the local root manifest.</param>
    /// <param name="maxBytes">Maximum allowed file size in bytes.</param>
    /// <param name="now">The current UTC timestamp.</param>
    /// <param name="cancellationToken">A token that cancels the file read.</param>
    /// <returns>A validated snapshot when successful; otherwise <see langword="null"/>.</returns>
    private async Task<ManifestValidationContractSnapshot?> TryLoadLocalFileAsync(
        string path,
        int maxBytes,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            await using var stream = File.OpenRead(path);
            var raw = await ReadBoundedUtf8Async(stream, maxBytes, cancellationToken);
            return raw is null ? null : TryParseAndVerifyRootManifest(raw, "LocalFile", now);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Local fallback manifest could not be loaded.");
            return null;
        }
    }

    /// <summary>
    /// Loads and verifies the canonical repository <c>manifest/automaui.manifest.json</c> bundled as an embedded resource.
    /// </summary>
    /// <param name="now">The current UTC timestamp.</param>
    /// <returns>A validated snapshot when successful; otherwise <see langword="null"/>.</returns>
    private ManifestValidationContractSnapshot? TryLoadEmbeddedResource(DateTimeOffset now)
    {
        using var stream = typeof(CachingManifestSchemaProvider).Assembly.GetManifestResourceStream(EmbeddedResourceName);
        if (stream is null)
        {
            logger.LogError("Bundled canonical manifest resource '{ResourceName}' was not found.", EmbeddedResourceName);
            return null;
        }

        using var reader = new StreamReader(stream, Encoding.UTF8);
        var raw = reader.ReadToEnd();
        return TryParseAndVerifyRootManifest(raw, "EmbeddedFallback", now);
    }

    /// <summary>
    /// Parses and structurally verifies a root manifest document before trusting its <c>manifestValidation</c> contract.
    /// </summary>
    /// <param name="rawJson">The raw UTF-8 root manifest JSON.</param>
    /// <param name="source">The provenance label for the snapshot.</param>
    /// <param name="loadedAtUtc">The UTC timestamp when loaded.</param>
    /// <returns>A validated <see cref="ManifestValidationContractSnapshot"/>, or <see langword="null"/> if verification fails.</returns>
    internal static ManifestValidationContractSnapshot? TryParseAndVerifyRootManifest(
        string rawJson,
        string source,
        DateTimeOffset loadedAtUtc)
    {
        try
        {
            using var document = JsonDocument.Parse(rawJson, new JsonDocumentOptions
            {
                MaxDepth = 64,
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow
            });

            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            if (!root.TryGetProperty("format", out var formatEl) ||
                formatEl.ValueKind != JsonValueKind.String ||
                !string.Equals(formatEl.GetString(), "automaui.root.manifest", StringComparison.Ordinal))
            {
                return null;
            }

            if (!root.TryGetProperty("manifestVersion", out var manifestVersionEl) ||
                manifestVersionEl.ValueKind != JsonValueKind.String ||
                !SemanticVersion.TryParse(manifestVersionEl.GetString(), out var rootVersion))
            {
                return null;
            }

            if (!root.TryGetProperty("manifestValidation", out var validationEl) ||
                validationEl.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            if (!validationEl.TryGetProperty("currentSchemaVersion", out var currentSchemaEl) ||
                currentSchemaEl.ValueKind != JsonValueKind.String ||
                !SemanticVersion.TryParse(currentSchemaEl.GetString(), out var currentSchemaVersion))
            {
                return null;
            }

            if (!validationEl.TryGetProperty("supportedSchemaVersions", out var supportedEl) ||
                supportedEl.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var supportedVersions = new List<string>();
            foreach (var item in supportedEl.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String &&
                    SemanticVersion.TryParse(item.GetString(), out var ver))
                {
                    supportedVersions.Add(ver.Raw);
                }
            }

            if (supportedVersions.Count == 0)
            {
                return null;
            }

            if (!validationEl.TryGetProperty("customActionManifestSchema", out var schemaEl) ||
                schemaEl.ValueKind != JsonValueKind.Object ||
                !schemaEl.TryGetProperty("$schema", out var draftEl) ||
                !string.Equals(draftEl.GetString(), "https://json-schema.org/draft/2020-12/schema", StringComparison.Ordinal))
            {
                return null;
            }

            return new ManifestValidationContractSnapshot(
                rootVersion.Raw,
                currentSchemaVersion.Raw,
                supportedVersions,
                validationEl.GetRawText(),
                source,
                loadedAtUtc);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Reads UTF-8 text from a stream up to <paramref name="maxBytes"/> without buffering unbounded payloads.
    /// </summary>
    /// <param name="stream">The source stream.</param>
    /// <param name="maxBytes">The maximum permitted byte count.</param>
    /// <param name="cancellationToken">A token that cancels the read.</param>
    /// <returns>The UTF-8 string, or <see langword="null"/> if the stream exceeds <paramref name="maxBytes"/>.</returns>
    private static async Task<string?> ReadBoundedUtf8Async(
        Stream stream,
        int maxBytes,
        CancellationToken cancellationToken)
    {
        using var memory = new MemoryStream();
        var buffer = new byte[8192];
        var total = 0;

        while (true)
        {
            var read = await stream.ReadAsync(buffer, cancellationToken);
            if (read == 0)
            {
                break;
            }

            total += read;
            if (total > maxBytes)
            {
                return null;
            }

            memory.Write(buffer, 0, read);
        }

        return Encoding.UTF8.GetString(memory.GetBuffer(), 0, (int)memory.Length);
    }
}
