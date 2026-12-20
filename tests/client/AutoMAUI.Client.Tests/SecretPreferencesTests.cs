using System.Text;
using AutoMAUI.Client.Cli.Services;
using AutoMAUI.Client.Core.Api.Clients;
using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;
using AutoMAUI.Client.Core.Services;
using Xunit;

namespace AutoMAUI.Client.Tests;

/// <summary>
/// Unit tests verifying the shared <see cref="ISecretPreferences"/> abstraction and platform-specific
/// storage behavior for Console (DPAPI / OS-encrypted, zero plaintext on disk), Blazor WASM (memory-only),
/// and MAUI-compatible persistent secure storage.
/// </summary>
public sealed class SecretPreferencesTests
{
    /// <summary>
    /// Verifies Console <see cref="ConsoleOsSecretStore"/> encrypts credentials using OS protection (Windows DPAPI on Windows),
    /// persists across instances, and never writes plaintext secret values to disk.
    /// </summary>
    [Fact]
    public async Task ConsoleOsSecretStore_EncryptsOnDisk_PersistsAcrossInstances_AndNeverWritesPlaintext()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"automaui-cli-sec-{Guid.NewGuid():N}.enc");
        const string secretValue = "SUPER_SECRET_CONSOLE_TOKEN_XYZ987";

        try
        {
            var store1 = new ConsoleOsSecretStore(tempFile);
            Assert.True(store1.IsSupported);

            await store1.SetAsync("temp.colab", secretValue);
            Assert.True(File.Exists(tempFile));

            // On-disk bytes must NOT contain the plaintext secret.
            var rawDiskText = Encoding.UTF8.GetString(await File.ReadAllBytesAsync(tempFile));
            Assert.DoesNotContain(secretValue, rawDiskText, StringComparison.Ordinal);

            // Second instance reads and decrypts the same secret.
            var store2 = new ConsoleOsSecretStore(tempFile);
            Assert.Equal(secretValue, await store2.GetAsync("temp.colab"));

            // Removal deletes the key cleanly.
            await store2.RemoveAsync("temp.colab");
            Assert.Null(await store2.GetAsync("temp.colab"));
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }

    /// <summary>
    /// Verifies <see cref="SecretPreferencesBase"/> (used by WASM in-memory mode and MAUI/Console) stages temporary credentials,
    /// submits write-only to the Server API, clears the staged local secret on success, and supports metadata/validation/deletion.
    /// </summary>
    [Fact]
    public async Task SecretPreferences_WasmInMemoryMode_SubmitsWriteOnlyAndClearsTemporarySecret()
    {
        var memStore = new InMemorySecretStore(isSupported: false);
        var fakeApi = new FakeSecretsApiClient();
        var wasmPrefs = new SecretPreferencesBase(memStore, fakeApi, "Browser memory only");

        Assert.False(wasmPrefs.SupportsPersistentLocalStorage);

        await wasmPrefs.SaveTemporarySecretAsync("draft.colab", "TEMP_ADC_BASE64");
        Assert.Equal("TEMP_ADC_BASE64", await wasmPrefs.GetTemporarySecretAsync("draft.colab"));

        var submitted = await wasmPrefs.SubmitSecretAsync(
            "colab.personal",
            "TEMP_ADC_BASE64",
            ComputeProviderKind.GoogleColab,
            clearTemporaryKey: "draft.colab");

        Assert.True(submitted.IsSuccess);
        Assert.Equal("secret:colab.personal", submitted.Value!.Reference);
        Assert.Equal(1, submitted.Value.KeyVersion);
        // Temporary staged secret must be cleared immediately after submission.
        Assert.Null(await wasmPrefs.GetTemporarySecretAsync("draft.colab"));

        // Rotate without recreating profile.
        var rotated = await wasmPrefs.SubmitSecretAsync("secret:colab.personal", "ROTATED_ADC_BASE64", ComputeProviderKind.GoogleColab);
        Assert.True(rotated.IsSuccess);
        Assert.Equal(2, rotated.Value!.KeyVersion);

        // Validate reference & delete.
        var validation = await wasmPrefs.ValidateSecretReferenceAsync("secret:colab.personal");
        Assert.True(validation.IsSuccess);
        Assert.True(validation.Value!.IsValid);

        var deleted = await wasmPrefs.DeleteSecretAsync("secret:colab.personal");
        Assert.True(deleted.IsSuccess);
    }

    /// <summary>
    /// Verifies <see cref="ConsoleSecretPreferences"/> reports persistent OS-backed local storage support.
    /// </summary>
    [Fact]
    public void ConsoleSecretPreferences_ReportsPersistentOsBackedStorage()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"automaui-cli-pref-{Guid.NewGuid():N}.enc");
        var prefs = new ConsoleSecretPreferences(new ConsoleOsSecretStore(tempFile), new FakeSecretsApiClient());

        Assert.True(prefs.SupportsPersistentLocalStorage);
        Assert.False(string.IsNullOrWhiteSpace(prefs.StorageDescription));
    }

    /// <summary>
    /// Deterministic in-memory fake <see cref="ISecretsApiClient"/> for offline client unit tests.
    /// </summary>
    private sealed class FakeSecretsApiClient : ISecretsApiClient
    {
        private readonly Dictionary<string, (SecretMetadataResponse Meta, string Value)> _store = new(StringComparer.Ordinal);

        public Task<ApiResult<SecretListResponse>> ListAsync(ComputeProviderKind? provider = null, CancellationToken cancellationToken = default)
        {
            var items = _store.Values
                .Where(x => !provider.HasValue || x.Meta.Provider == provider.Value)
                .Select(static x => x.Meta)
                .ToArray();
            return Task.FromResult(ApiResult<SecretListResponse>.Success(new SecretListResponse(items, items.Length)));
        }

        public Task<ApiResult<SecretMetadataResponse>> GetMetadataAsync(string reference, CancellationToken cancellationToken = default)
        {
            return _store.TryGetValue(reference, out var entry)
                ? Task.FromResult(ApiResult<SecretMetadataResponse>.Success(entry.Meta))
                : Task.FromResult(ApiResult<SecretMetadataResponse>.Failure(new ApiError(ApiErrorKind.NotFound, "Not found.")));
        }

        public Task<ApiResult<SecretMetadataResponse>> CreateAsync(CreateSecretRequest request, CancellationToken cancellationToken = default)
        {
            var now = DateTimeOffset.UtcNow;
            var meta = new SecretMetadataResponse(request.Reference, request.Provider, request.Category ?? "ProviderCredential", request.Description, 1, now, now, null);
            _store[request.Reference] = (meta, request.Value);
            return Task.FromResult(ApiResult<SecretMetadataResponse>.Success(meta));
        }

        public Task<ApiResult<SecretMetadataResponse>> RotateAsync(string reference, RotateSecretRequest request, CancellationToken cancellationToken = default)
        {
            var now = DateTimeOffset.UtcNow;
            var nextVersion = _store.TryGetValue(reference, out var existing) ? existing.Meta.KeyVersion + 1 : 1;
            var meta = new SecretMetadataResponse(reference, request.Provider, request.Category ?? "ProviderCredential", request.Description, nextVersion, existing.Meta?.CreatedAtUtc ?? now, now, nextVersion > 1 ? now : null);
            _store[reference] = (meta, request.Value);
            return Task.FromResult(ApiResult<SecretMetadataResponse>.Success(meta));
        }

        public Task<ApiResult<bool>> DeleteAsync(string reference, CancellationToken cancellationToken = default)
        {
            _store.Remove(reference);
            return Task.FromResult(ApiResult<bool>.Success(true));
        }

        public Task<ApiResult<SecretReferenceValidationResponse>> ValidateAsync(string reference, CancellationToken cancellationToken = default)
        {
            var exists = _store.ContainsKey(reference);
            return Task.FromResult(ApiResult<SecretReferenceValidationResponse>.Success(
                new SecretReferenceValidationResponse(reference, "SecretStore", exists, exists ? "Valid" : "Missing", DateTimeOffset.UtcNow)));
        }
    }
}
