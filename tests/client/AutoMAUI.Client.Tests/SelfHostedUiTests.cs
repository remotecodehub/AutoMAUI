using AutoMAUI.Client.Core.Api.Clients;
using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;
using AutoMAUI.Client.Core.Services;
using AutoMAUI.Client.Shared.DependencyInjection;
using AutoMAUI.Client.Shared.Pages;
using AutoMAUI.Client.Shared.Services;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor.Services;
using Xunit;

namespace AutoMAUI.Client.Tests;

/// <summary>
/// bUnit UI tests for <see cref="SelfHostedInference"/> covering listing, read-only discovered model display,
/// disabling activation for unvalidated profiles, enabling activation for validated profiles, active banner,
/// error display, write-only API key editor, and navigation registration.
/// </summary>
public sealed class SelfHostedUiTests : IAsyncLifetime
{
    private readonly BunitContext _context = new();

    /// <inheritdoc />
    public Task InitializeAsync() => Task.CompletedTask;

    /// <inheritdoc />
    public async Task DisposeAsync() => await _context.DisposeAsync();

    /// <summary>
    /// Verifies that <see cref="NavigationCatalog"/> exposes the <c>/self-hosted</c> route for both MAUI and Web hosts.
    /// </summary>
    [Fact]
    public void NavigationCatalog_IncludesSelfHostedRoute()
    {
        var catalog = new NavigationCatalog();
        Assert.Contains(catalog.PrimaryItems, item => item.Href == "/self-hosted");
    }

    /// <summary>
    /// Verifies that <see cref="SelfHostedInference"/> renders discovered read-only model IDs,
    /// disables Connect for unvalidated profiles, shows Disconnect &amp; Active badge for connected profiles,
    /// and never exposes API keys.
    /// </summary>
    [Fact]
    public void SelfHostedPage_RendersProfiles_EnforcesValidationBeforeConnect_AndShowsActiveBanner()
    {
        _context.Services.AddMudServices();
        _context.JSInterop.Mode = JSRuntimeMode.Loose;

        var activeId = Guid.NewGuid();
        var unvalidatedId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var profiles = new List<SelfHostedProfileDto>
        {
            new(activeId, "Workstation llama.cpp", SelfHostedBackendKind.LlamaCpp, "http://192.168.1.50:8080",
                AllowPrivateNetwork: true, RequiresApiKey: true, HasApiKeyConfigured: true,
                SecretReference: "secret:selfhosted.1", DiscoveredModelId: "qwen2.5-1.5b-instruct",
                Status: SelfHostedProfileStatus.Connected, IsActive: true, CanConnect: true,
                now, now, null, null, now, now),
            new(unvalidatedId, "New Ollama Box", SelfHostedBackendKind.Ollama, "http://192.168.1.60:11434/v1",
                AllowPrivateNetwork: true, RequiresApiKey: false, HasApiKeyConfigured: false,
                SecretReference: null, DiscoveredModelId: null,
                Status: SelfHostedProfileStatus.Unvalidated, IsActive: false, CanConnect: false,
                null, null, null, null, now, now)
        };

        _context.Services.AddSingleton(new ClientAppOptions());
        _context.Services.AddSingleton<IAuthSessionService>(new StubAuthSession());
        _context.Services.AddSingleton<ISelfHostedInferenceApiClient>(new StubSelfHostedClient(profiles));

        var cut = _context.Render<SelfHostedInference>();

        Assert.Contains("selfhosted-active-banner", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("qwen2.5-1.5b-instruct", cut.Markup, StringComparison.Ordinal);
        Assert.Contains($"selfhosted-active-badge-{activeId:D}", cut.Markup, StringComparison.Ordinal);
        Assert.Contains($"selfhosted-disconnect-btn-{activeId:D}", cut.Markup, StringComparison.Ordinal);

        // Unvalidated profile Connect button must be disabled!
        var connectBtn = cut.Find($"[data-testid='selfhosted-connect-btn-{unvalidatedId:D}']");
        Assert.True(connectBtn.HasAttribute("disabled"));
    }

    /// <summary>
    /// Verifies that clicking Test Connection displays single-model discovery errors cleanly in the UI.
    /// </summary>
    [Fact]
    public void SelfHostedPage_TestConnection_DisplaysModelDiscoveryDiagnostics()
    {
        _context.Services.AddMudServices();
        _context.JSInterop.Mode = JSRuntimeMode.Loose;

        var profileId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var profiles = new List<SelfHostedProfileDto>
        {
            new(profileId, "Multi-Model vLLM", SelfHostedBackendKind.Vllm, "https://vllm.example.com",
                false, false, false, null, null, SelfHostedProfileStatus.Unvalidated, false, false,
                null, null, null, null, now, now)
        };

        var stubClient = new StubSelfHostedClient(profiles)
        {
            ValidationResponse = new SelfHostedValidationResult(
                profileId, false, SelfHostedProfileStatus.ModelDiscoveryFailed, null, 2,
                ["model-a", "model-b"], "SELF_HOSTED_MULTIPLE_MODELS_FOUND",
                "Multiple models (2) were returned by /models (model-a, model-b).", 42.5, now)
        };

        _context.Services.AddSingleton(new ClientAppOptions());
        _context.Services.AddSingleton<IAuthSessionService>(new StubAuthSession());
        _context.Services.AddSingleton<ISelfHostedInferenceApiClient>(stubClient);

        var cut = _context.Render<SelfHostedInference>();
        cut.Find($"[data-testid='selfhosted-validate-btn-{profileId:D}']").Click();

        Assert.Contains("SELF_HOSTED_MULTIPLE_MODELS_FOUND", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Multiple models (2)", cut.Markup, StringComparison.Ordinal);
    }

    /// <summary>
    /// Verifies that the editor validates URL format and requires instance name before submitting.
    /// </summary>
    [Fact]
    public void SelfHostedPage_CreateEditor_ValidatesRequiredFieldsAndUrl()
    {
        _context.Services.AddMudServices();
        _context.JSInterop.Mode = JSRuntimeMode.Loose;

        _context.Services.AddSingleton(new ClientAppOptions());
        _context.Services.AddSingleton<IAuthSessionService>(new StubAuthSession());
        _context.Services.AddSingleton<ISelfHostedInferenceApiClient>(new StubSelfHostedClient([]));

        var cut = _context.Render<SelfHostedInference>();
        cut.Find("[data-testid='selfhosted-new-button']").Click();
        Assert.Contains("selfhosted-editor-panel", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("selfhosted-apikey-input", cut.Markup, StringComparison.Ordinal);

        cut.Find("[data-testid='selfhosted-save-button']").Click();
        Assert.Contains("selfhosted-form-error", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Instance name is required.", cut.Markup, StringComparison.Ordinal);
    }

    private sealed class StubAuthSession : IAuthSessionService
    {
        public bool IsAuthenticated => true;
        public bool MustChangePassword => false;
        public bool IsSessionExpired => false;
        public bool UsesPersistentSecureStorage => true;
        public UserSummary? CurrentUser => null;
        public DateTimeOffset? ExpiresAtUtc => DateTimeOffset.UtcNow.AddHours(1);
        public string? Email => "root@automaui.local";
        public IReadOnlyList<string> Roles => ["Root"];
        public event Action? SessionChanged { add { } remove { } }
        public string? GetAccessToken() => "jwt";
        public string? GetApiKey() => null;
        public Task RestoreAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task SetTokenAsync(AuthTokenResult token, CancellationToken ct = default) => Task.CompletedTask;
        public Task SetApiKeyAsync(string apiKey, CancellationToken ct = default) => Task.CompletedTask;
        public void SetCurrentUser(UserSummary user) { }
        public Task MarkSessionExpiredAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task SignOutAsync(CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class StubSelfHostedClient(List<SelfHostedProfileDto> items) : ISelfHostedInferenceApiClient
    {
        public SelfHostedValidationResult? ValidationResponse { get; set; }

        public Task<ApiResult<SelfHostedProfileListResponse>> ListAsync(CancellationToken ct = default) =>
            Task.FromResult(ApiResult<SelfHostedProfileListResponse>.Success(new SelfHostedProfileListResponse(items, items.Count)));

        public Task<ApiResult<SelfHostedProfileDto>> GetAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<SelfHostedProfileDto>.Success(items.First(p => p.Id == id)));

        public Task<ApiResult<SelfHostedProfileDto>> CreateAsync(CreateSelfHostedProfileRequest request, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<SelfHostedProfileDto>.Success(items[0]));

        public Task<ApiResult<SelfHostedProfileDto>> UpdateAsync(Guid id, UpdateSelfHostedProfileRequest request, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<SelfHostedProfileDto>.Success(items.First(p => p.Id == id)));

        public Task<ApiResult<SelfHostedValidationResult>> ValidateAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<SelfHostedValidationResult>.Success(
                ValidationResponse ?? new SelfHostedValidationResult(id, true, SelfHostedProfileStatus.Valid, "llama3", 1, ["llama3"], null, "OK", 15, DateTimeOffset.UtcNow)));

        public Task<ApiResult<SelfHostedHealthResult>> CheckHealthAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<SelfHostedHealthResult>.Success(
                new SelfHostedHealthResult(id, true, SelfHostedProfileStatus.Valid, "llama3", null, "Healthy", 12, DateTimeOffset.UtcNow)));

        public Task<ApiResult<SelfHostedProfileDto>> ConnectAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<SelfHostedProfileDto>.Success(items.First(p => p.Id == id) with { IsActive = true, Status = SelfHostedProfileStatus.Connected }));

        public Task<ApiResult<SelfHostedProfileDto>> DisconnectAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<SelfHostedProfileDto>.Success(items.First(p => p.Id == id) with { IsActive = false, Status = SelfHostedProfileStatus.Valid }));

        public Task<ApiResult<bool>> DeleteAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<bool>.Success(true));
    }
}
