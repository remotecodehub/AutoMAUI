using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using AutoMAUI.Client.Core.Api.Contracts;

namespace AutoMAUI.Client.Core.Services;

/// <summary>Loads the canonical public manifest with bounded in-memory caching and fail-safe diagnostics.</summary>
/// <param name="httpClient">The dedicated public manifest HTTP client.</param>
public sealed partial class PublicManifestService(HttpClient httpClient) : IPublicManifestService
{
    /// <summary>The canonical read-only manifest endpoint.</summary>
    public const string CanonicalUrl = "https://manifest.automaui.tech/automaui.manifest.json";
    /// <summary>The maximum accepted document size in bytes.</summary>
    public const int MaximumBytes = 1_048_576;
    /// <summary>The in-memory cache lifetime.</summary>
    public static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(15);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private PublicManifestSnapshot? _cached;

    /// <inheritdoc />
    public async Task<PublicManifestSnapshot> GetAsync(CancellationToken cancellationToken = default)
    {
        if (_cached is { FetchedAtUtc: { } fetchedAt } cached && DateTimeOffset.UtcNow - fetchedAt < CacheDuration)
            return cached with { IsCached = true };
        return await FetchAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task<PublicManifestSnapshot> RefreshAsync(CancellationToken cancellationToken = default) => FetchAsync(cancellationToken);

    /// <summary>Fetches, size-bounds, parses, and checks the root manifest.</summary>
    private async Task<PublicManifestSnapshot> FetchAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, CanonicalUrl);
            using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return Unavailable($"Public manifest request returned HTTP {(int)response.StatusCode}.");
            if (response.Content.Headers.ContentLength > MaximumBytes)
                return Unavailable("Public manifest exceeded the supported size limit.");
            await using var contentStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var buffer = new MemoryStream();
            var chunk = new byte[8192];
            while (true)
            {
                var count = await contentStream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false);
                if (count == 0) break;
                if (buffer.Length + count > MaximumBytes) return Unavailable("Public manifest exceeded the supported size limit.");
                await buffer.WriteAsync(chunk.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
            }
            var bytes = buffer.ToArray();
            using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32 });
            var root = document.RootElement;
            var manifest = new PublicManifestDocument
            {
                Format = ReadString(root, "format"), SchemaVersion = ReadString(root, "schemaVersion"),
                ManifestVersion = ReadString(root, "manifestVersion"),
                BuiltInPackage = Clone(root, "builtInPackage"), ManifestValidation = Clone(root, "manifestValidation"),
                Components = ReadComponents(root)
            };
            var validationFormat = ReadString(manifest.ManifestValidation, "format");
            var validationSchema = ReadString(manifest.ManifestValidation, "schemaVersion");
            var componentIds = manifest.Components.Select(static component => component.Id).ToArray();
            var componentsValid = manifest.Components.Count > 0 && componentIds.Distinct(StringComparer.Ordinal).Count() == componentIds.Length &&
                manifest.Components.All(component => Regex.IsMatch(component.Id, "^[a-z][a-z0-9-]{1,63}$", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking) &&
                    SemVerRegex().IsMatch(component.Version) && component.Compatibility.ValueKind == JsonValueKind.Object) &&
                componentIds.Contains("server-api", StringComparer.Ordinal) && componentIds.Contains("maui-client", StringComparer.Ordinal) && componentIds.Contains("web-client", StringComparer.Ordinal);
            var compatible = manifest.Format == "automaui.root.manifest" && manifest.SchemaVersion == "1.0.0" &&
                SemVerRegex().IsMatch(manifest.ManifestVersion) && manifest.BuiltInPackage.ValueKind == JsonValueKind.Object &&
                ReadString(manifest.BuiltInPackage, "id") == "automaui.core" &&
                manifest.ManifestValidation.ValueKind == JsonValueKind.Object &&
                validationFormat == "automaui.custom-action.manifest" && SemVerRegex().IsMatch(validationSchema) && componentsValid;
            var result = new PublicManifestSnapshot(manifest, DateTimeOffset.UtcNow, false, compatible,
                compatible ? null : "The public manifest uses missing or unsupported format, schema, version, or sub-manifest metadata.");
            _cached = result;
            return result;
        }
        catch (JsonException)
        {
            return Unavailable("The public manifest contains invalid JSON.");
        }
        catch (HttpRequestException)
        {
            return Unavailable("The public manifest is currently unavailable. Cached metadata can be refreshed when online.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Unavailable("The public manifest request timed out.");
        }
        finally { _gate.Release(); }
    }

    /// <summary>Creates an unavailable result while retaining a previously cached document.</summary>
    private PublicManifestSnapshot Unavailable(string diagnostic) => _cached is { } cached
        ? cached with { IsCached = true, Diagnostic = diagnostic }
        : new PublicManifestSnapshot(null, null, false, false, diagnostic);
    /// <summary>Reads a string property without throwing for malformed shape.</summary>
    private static string ReadString(JsonElement element, string property) => element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;
    /// <summary>Clones a JSON property so it outlives its source document.</summary>
    private static JsonElement Clone(JsonElement element, string property) => element.TryGetProperty(property, out var value) ? value.Clone() : default;
    /// <summary>Reads versioned built-in components and clones compatibility metadata.</summary>
    private static IReadOnlyList<PublicManifestComponent> ReadComponents(JsonElement root)
    {
        if (!root.TryGetProperty("builtInPackage", out var package) || !package.TryGetProperty("components", out var items) || items.ValueKind != JsonValueKind.Array) return [];
        return items.EnumerateArray().Select(item => new PublicManifestComponent(ReadString(item, "id"), ReadString(item, "version"), Clone(item, "compatibility"))).ToArray();
    }
    /// <summary>Provides the semantic version pattern used by the published contract.</summary>
    [GeneratedRegex("^(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)(-[0-9A-Za-z.-]+)?(\\+[0-9A-Za-z.-]+)?$")]
    private static partial Regex SemVerRegex();
}
