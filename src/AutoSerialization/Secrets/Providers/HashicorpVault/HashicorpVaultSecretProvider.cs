using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using AutoSerialization.Secrets;

namespace AutoSerialization.Secrets.Providers.HashicorpVault;

/// <summary>
/// Concrete secret provider adapter for HashiCorp Vault (Issue #5).
/// Connects to Vault (Vault 2.2 / hashicorp/vault:latest) using HTTP API,
/// resolving secrets from KV v2 or KV v1 secret engines.
/// </summary>
public sealed class HashicorpVaultSecretProvider : ISecretProvider, IDisposable
{
    private const string ProviderIdentifier = "vault";
    private readonly HashicorpVaultConfiguration _config;
    private readonly HttpClient _httpClient;
    private readonly bool _ownsHttpClient;

    public string ProviderName => ProviderIdentifier;

    public HashicorpVaultConfiguration Configuration => _config;

    public HashicorpVaultSecretProvider(HashicorpVaultConfiguration config)
        : this(config, CreateDefaultHttpClient(config), ownsHttpClient: true)
    {
    }

    public HashicorpVaultSecretProvider(HashicorpVaultConfiguration config, HttpClient httpClient, bool ownsHttpClient = false)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _ownsHttpClient = ownsHttpClient;
    }

    public async Task<SecretResolutionResult> ResolveSecretAsync(
        SecretResolutionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var reference = request.Reference;

        // 1. Validate configuration
        if (string.IsNullOrWhiteSpace(_config.Token))
        {
            return SecretResolutionResult.ConfigurationInvalid(
                reference,
                ProviderName,
                $"Vault authentication token is not configured for provider '{ProviderName}'.");
        }

        if (string.IsNullOrWhiteSpace(reference.Path))
        {
            return SecretResolutionResult.InvalidReference(
                reference,
                ProviderName,
                $"Secret reference for '{reference.LogicalName}' does not specify a valid Vault path.");
        }

        // 2. Normalize path and build target URL
        string normalizedPath = NormalizePath(reference.Path, _config.MountPath);
        string? targetKey = reference.Key;

        try
        {
            return await QueryVaultAsync(reference, normalizedPath, targetKey, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (HttpRequestException ex)
        {
            return SecretResolutionResult.ProviderUnavailable(
                reference,
                ProviderName,
                $"HashiCorp Vault provider is unreachable at '{_config.GetRedactedServerUrl()}': {ex.HttpRequestError}.");
        }
        catch (TaskCanceledException)
        {
            return SecretResolutionResult.ProviderUnavailable(
                reference,
                ProviderName,
                $"HashiCorp Vault provider timed out after {_config.Timeout.TotalSeconds} seconds at '{_config.GetRedactedServerUrl()}'.");
        }
        catch (Exception ex)
        {
            return SecretResolutionResult.ProviderError(
                reference,
                ProviderName,
                $"Unexpected error communicating with HashiCorp Vault: {ex.GetType().Name}.");
        }
    }

    private async Task<SecretResolutionResult> QueryVaultAsync(
        SecretReference reference,
        string normalizedPath,
        string? targetKey,
        CancellationToken cancellationToken)
    {
        // Try direct path first
        var (status, data, message) = await FetchKvDataAsync(normalizedPath, cancellationToken).ConfigureAwait(false);

        if (status == HttpStatusCode.OK && data != null)
        {
            return ExtractValueFromData(reference, normalizedPath, targetKey, data);
        }

        // If direct path returned 404 and path has multiple segments and no explicit key was given,
        // try parent path with the last segment as key (e.g. "erp/api-key" -> path "erp", key "api-key")
        if (status == HttpStatusCode.NotFound && string.IsNullOrEmpty(targetKey) && normalizedPath.Contains('/'))
        {
            int lastSlash = normalizedPath.LastIndexOf('/');
            string parentPath = normalizedPath[..lastSlash];
            string inferredKey = normalizedPath[(lastSlash + 1)..];

            var (parentStatus, parentData, _) = await FetchKvDataAsync(parentPath, cancellationToken).ConfigureAwait(false);
            if (parentStatus == HttpStatusCode.OK && parentData != null)
            {
                return ExtractValueFromData(reference, parentPath, inferredKey, parentData);
            }
        }

        return MapHttpStatusToResult(status, reference, normalizedPath, message);
    }

    private async Task<(HttpStatusCode Status, Dictionary<string, string>? Data, string? Message)> FetchKvDataAsync(
        string path,
        CancellationToken cancellationToken)
    {
        string endpointPath = _config.EngineVersion == VaultEngineVersion.V2
            ? $"v1/{_config.MountPath}/data/{path}"
            : $"v1/{_config.MountPath}/{path}";

        using var httpRequest = new HttpRequestMessage(HttpMethod.Get, new Uri(_config.ServerUrl, endpointPath));
        httpRequest.Headers.Add("X-Vault-Token", _config.Token);

        if (!string.IsNullOrWhiteSpace(_config.Namespace))
        {
            httpRequest.Headers.Add("X-Vault-Namespace", _config.Namespace);
        }

        using var response = await _httpClient.SendAsync(httpRequest, cancellationToken).ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.OK)
        {
            using var responseStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(responseStream, cancellationToken: cancellationToken).ConfigureAwait(false);

            var dataDict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            JsonElement root = doc.RootElement;
            JsonElement dataElem;

            if (_config.EngineVersion == VaultEngineVersion.V2)
            {
                // KV v2: root.data.data
                if (root.TryGetProperty("data", out var outerData) &&
                    outerData.TryGetProperty("data", out var innerData) &&
                    innerData.ValueKind == JsonValueKind.Object)
                {
                    dataElem = innerData;
                }
                else
                {
                    return (response.StatusCode, null, "Malformed KV v2 response structure.");
                }
            }
            else
            {
                // KV v1: root.data
                if (root.TryGetProperty("data", out var directData) &&
                    directData.ValueKind == JsonValueKind.Object)
                {
                    dataElem = directData;
                }
                else
                {
                    return (response.StatusCode, null, "Malformed KV v1 response structure.");
                }
            }

            foreach (var prop in dataElem.EnumerateObject())
            {
                dataDict[prop.Name] = prop.Value.ValueKind == JsonValueKind.String
                    ? prop.Value.GetString() ?? string.Empty
                    : prop.Value.GetRawText();
            }

            return (response.StatusCode, dataDict, null);
        }

        return (response.StatusCode, null, null);
    }

    private SecretResolutionResult ExtractValueFromData(
        SecretReference reference,
        string path,
        string? targetKey,
        Dictionary<string, string> data)
    {
        if (data.Count == 0)
        {
            return SecretResolutionResult.NotFound(
                reference,
                ProviderName,
                $"Secret at path '{path}' exists but contains no data entries.");
        }

        // 1. Explicit key specified
        if (!string.IsNullOrWhiteSpace(targetKey))
        {
            if (data.TryGetValue(targetKey, out var val))
            {
                return SecretResolutionResult.Success(reference, val);
            }

            return SecretResolutionResult.NotFound(
                reference,
                ProviderName,
                $"Secret at path '{path}' was found, but key '{targetKey}' does not exist in secret payload.");
        }

        // 2. Single entry in data: automatically return that value
        if (data.Count == 1)
        {
            return SecretResolutionResult.Success(reference, data.Values.First());
        }

        // 3. Check for standard convention keys: "value" or matching the logical name
        if (data.TryGetValue("value", out var valueVal))
        {
            return SecretResolutionResult.Success(reference, valueVal);
        }

        if (data.TryGetValue(reference.LogicalName, out var namedVal))
        {
            return SecretResolutionResult.Success(reference, namedVal);
        }

        // 4. Ambiguous multiple keys without key specification
        string availableKeys = string.Join(", ", data.Keys.Select(k => $"'{k}'"));
        return SecretResolutionResult.InvalidReference(
            reference,
            ProviderName,
            $"Secret at path '{path}' contains multiple keys ({availableKeys}). Reference must specify the target key using '#key' or 'path/key'.");
    }

    private SecretResolutionResult MapHttpStatusToResult(
        HttpStatusCode status,
        SecretReference reference,
        string path,
        string? customMessage)
    {
        return status switch
        {
            HttpStatusCode.NotFound => SecretResolutionResult.NotFound(
                reference,
                ProviderName,
                $"Secret '{reference.LogicalName}' not found in Vault at path '{path}'."),

            HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized => SecretResolutionResult.AuthenticationFailed(
                reference,
                ProviderName,
                $"Authentication or authorization failed for HashiCorp Vault at '{_config.GetRedactedServerUrl()}'."),

            _ => SecretResolutionResult.ProviderError(
                reference,
                ProviderName,
                customMessage ?? $"HashiCorp Vault returned HTTP {(int)status} ({status}) for secret '{reference.LogicalName}'.")
        };
    }

    private static string NormalizePath(string declaredPath, string mountPath)
    {
        string trimmed = declaredPath.Trim().TrimStart('/');

        // If declared path explicitly starts with the mount, strip it to prevent /v1/secret/data/secret/...
        string mountPrefix = mountPath.Trim('/') + "/";
        if (trimmed.StartsWith(mountPrefix, StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[mountPrefix.Length..];
        }

        // Also check if user passed "data/..." in KV v2
        if (trimmed.StartsWith("data/", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[5..];
        }

        return trimmed.TrimStart('/');
    }

    private static HttpClient CreateDefaultHttpClient(HashicorpVaultConfiguration config)
    {
        var handler = new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(5)
        };

        if (config.SkipTlsVerification)
        {
            handler.SslOptions.RemoteCertificateValidationCallback = (_, _, _, _) => true;
        }

        return new HttpClient(handler, disposeHandler: true)
        {
            BaseAddress = config.ServerUrl,
            Timeout = config.Timeout
        };
    }

    public void Dispose()
    {
        if (_ownsHttpClient)
        {
            _httpClient.Dispose();
        }
    }
}
