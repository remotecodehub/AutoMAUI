using AutoMAUI.Client.Core.Api.Clients;
using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;
using AutoMAUI.Client.Core.Services;
using AutoMAUI.Client.Shared.DependencyInjection;
using AutoMAUI.Client.Shared.Layout;
using AutoMAUI.Client.Shared.Pages;
using AutoMAUI.Client.Shared.Services;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor.Services;
using Xunit;

namespace AutoMAUI.Client.Tests;

/// <summary>
/// bUnit UI tests verifying the GPU count rendering fix (<c>T4 (x1)</c>),
/// instance connect/disconnect controls, multi-select API key permissions,
/// and Root-only Server Administration navigation and access guards.
/// </summary>
public sealed class AdminAndTypedControlsTests : IAsyncLifetime
{
    private readonly BunitContext _context = new();

    /// <inheritdoc />
    public Task InitializeAsync() => Task.CompletedTask;

    /// <inheritdoc />
    public async Task DisposeAsync() => await _context.DisposeAsync();

    /// <summary>
    /// Verifies that <see cref="InferenceInstances"/> renders <c>T4 (x1)</c> (never literal <c>x@instance.RequestedGpuCount</c>)
    /// and shows Connect/Disconnect controls according to instance connection state.
    /// </summary>
    [Fact]
    public void InferenceInstances_RendersEvaluatedGpuCount_AndConnectionControls()
    {
        _context.Services.AddMudServices();
        _context.JSInterop.Mode = JSRuntimeMode.Loose;

        var connectedId = Guid.NewGuid();
        var readyId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        _context.Services.AddSingleton(new ClientAppOptions());
        _context.Services.AddSingleton<IClientHostCapabilities>(new DefaultClientHostCapabilities(ClientHostKind.MauiDesktop));
        _context.Services.AddSingleton<IProvisioningApiClient>(new StubProvisioningApiClient(
        [
            new ProvisionedInstanceResponse(
                connectedId, ComputeProviderKind.GoogleColab, "colab-1", "notebook", "Qwen/Test", "qwen.gguf", null,
                "T4", 1, 16, 4096, -1, ProvisioningLifecycleState.Ready, "https://active.trycloudflare.com",
                TunnelMode.CloudflareQuickTunnel, "https://active.trycloudflare.com", "s1", "Running",
                now, now, now, null, null, null, false, true, true, null, null, null, null, null, null,
                IsConnected: true, IsArchived: false, ArchivedAtUtc: null),
            new ProvisionedInstanceResponse(
                readyId, ComputeProviderKind.RunPod, "rp-1", "inference", "Qwen/Test", "qwen2.gguf", null,
                "RTX 4090", 2, 24, 4096, -1, ProvisioningLifecycleState.Ready, "https://rp.example.com",
                TunnelMode.None, null, null, null,
                now, now, now, null, null, null, false, true, true, null, null, null, null, null, null,
                IsConnected: false, IsArchived: false, ArchivedAtUtc: null)
        ]));

        var cut = _context.Render<InferenceInstances>();

        Assert.Contains("T4 (x1)", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("RTX 4090 (x2)", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("x@instance.RequestedGpuCount", cut.Markup, StringComparison.Ordinal);
        Assert.Contains($"instance-connected-badge-{connectedId:D}", cut.Markup, StringComparison.Ordinal);
        Assert.Contains($"disconnect-instance-{connectedId:D}", cut.Markup, StringComparison.Ordinal);
        Assert.Contains($"connect-instance-{readyId:D}", cut.Markup, StringComparison.Ordinal);
    }

    /// <summary>
    /// Verifies that <see cref="ApiKeys"/> uses a typed multi-select permission dropdown instead of free-text CSV input.
    /// </summary>
    [Fact]
    public void ApiKeys_UsesTypedMultiSelectPermissionsDropdown()
    {
        _context.Services.AddMudServices();
        _context.JSInterop.Mode = JSRuntimeMode.Loose;

        _context.Services.AddSingleton(new ClientAppOptions());
        _context.Services.AddSingleton<IAuthSessionService>(new StubAuthSessionService(["Root"]));
        _context.Services.AddSingleton<IApiKeysApiClient>(new StubApiKeysApiClient());

        var cut = _context.Render<ApiKeys>();

        Assert.Contains("apikey-scopes-select", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("apikey-scopes-input", cut.Markup, StringComparison.Ordinal);
    }

    /// <summary>
    /// Verifies that <see cref="NavMenu"/> and <see cref="Admin"/> restrict Server Administration strictly to Root users.
    /// </summary>
    [Fact]
    public void AdminUi_IsHiddenFromNonRoot_AndVisibleToRoot()
    {
        _context.Services.AddMudServices();
        _context.JSInterop.Mode = JSRuntimeMode.Loose;

        _context.Services.AddSingleton(new ClientAppOptions());
        _context.Services.AddSingleton<INavigationCatalog, NavigationCatalog>();
        _context.Services.AddSingleton<IAdminApiClient>(new StubAdminApiClient());

        // Non-Root user
        _context.Services.AddSingleton<IAuthSessionService>(new StubAuthSessionService(["Operator"]));
        var navNonRoot = _context.Render<NavMenu>();
        Assert.DoesNotContain("nav-admin-link", navNonRoot.Markup, StringComparison.Ordinal);

        var adminNonRoot = _context.Render<Admin>();
        Assert.Contains("admin-root-required-alert", adminNonRoot.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("admin-tabs", adminNonRoot.Markup, StringComparison.Ordinal);
    }

    /// <summary>
    /// Verifies that <see cref="NavMenu"/> and <see cref="Admin"/> render the full Root admin workspace for Root users.
    /// </summary>
    [Fact]
    public void AdminUi_RendersWorkspaceForRootUser()
    {
        _context.Services.AddMudServices();
        _context.JSInterop.Mode = JSRuntimeMode.Loose;

        _context.Services.AddSingleton(new ClientAppOptions());
        _context.Services.AddSingleton<INavigationCatalog, NavigationCatalog>();
        _context.Services.AddSingleton<IAdminApiClient>(new StubAdminApiClient());
        _context.Services.AddSingleton<IAuthSessionService>(new StubAuthSessionService(["Root"]));

        var navRoot = _context.Render<NavMenu>();
        Assert.Contains("nav-admin-link", navRoot.Markup, StringComparison.Ordinal);

        var adminRoot = _context.Render<Admin>();
        Assert.Contains("admin-tabs", adminRoot.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("admin-root-required-alert", adminRoot.Markup, StringComparison.Ordinal);
    }

    private sealed class StubAuthSessionService(IReadOnlyList<string> roles) : IAuthSessionService
    {
        public bool IsAuthenticated => true;
        public bool MustChangePassword => false;
        public bool IsSessionExpired => false;
        public bool UsesPersistentSecureStorage => true;
        public UserSummary? CurrentUser => null;
        public DateTimeOffset? ExpiresAtUtc => DateTimeOffset.UtcNow.AddHours(1);
        public string? Email => "user@automaui.local";
        public IReadOnlyList<string> Roles => roles;
        public event Action? SessionChanged { add { } remove { } }
        public string? GetAccessToken() => "token";
        public string? GetApiKey() => null;
        public Task RestoreAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task SetTokenAsync(AuthTokenResult token, CancellationToken ct = default) => Task.CompletedTask;
        public Task SetApiKeyAsync(string apiKey, CancellationToken ct = default) => Task.CompletedTask;
        public void SetCurrentUser(UserSummary user) { }
        public Task MarkSessionExpiredAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task SignOutAsync(CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class StubApiKeysApiClient : IApiKeysApiClient
    {
        public Task<ApiResult<SelectablePermissionsResponse>> ListSelectablePermissionsAsync(CancellationToken ct = default) =>
            Task.FromResult(ApiResult<SelectablePermissionsResponse>.Success(
                new SelectablePermissionsResponse(["configuration.read", "provisioning.instances.read"], 2)));
        public Task<ApiResult<ApiKeyListResponse>> ListAsync(CancellationToken ct = default) =>
            Task.FromResult(ApiResult<ApiKeyListResponse>.Success(new ApiKeyListResponse([], 0)));
        public Task<ApiResult<ApiKeyCreationResult>> CreateAsync(CreateApiKeyRequest request, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<ApiKeyCreationResult>.Failure(new ApiError(ApiErrorKind.ServerError, "Stub")));
        public Task<ApiResult<ApiKeyMetadata>> RevokeAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<ApiKeyMetadata>.Failure(new ApiError(ApiErrorKind.ServerError, "Stub")));
    }

    private sealed class StubAdminApiClient : IAdminApiClient
    {
        public Task<ApiResult<AdminResetReport>> ExecuteResetAsync(AdminResetRequest request, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<AdminResetReport>.Success(new AdminResetReport(true, true, true, 0, [], DateTimeOffset.UtcNow, "Preview")));
        public Task<ApiResult<IReadOnlyList<RuntimeConfigEntryDescriptor>>> GetRuntimeConfigAsync(CancellationToken ct = default) =>
            Task.FromResult(ApiResult<IReadOnlyList<RuntimeConfigEntryDescriptor>>.Success([]));
        public Task<ApiResult<RuntimeConfigPreviewResult>> PreviewRuntimeConfigAsync(PreviewRuntimeConfigRequest request, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<RuntimeConfigPreviewResult>.Success(new RuntimeConfigPreviewResult(true, false, [], [])));
        public Task<ApiResult<RuntimeConfigApplyResult>> ApplyRuntimeConfigAsync(ApplyRuntimeConfigRequest request, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<RuntimeConfigApplyResult>.Success(new RuntimeConfigApplyResult(0, false, [], DateTimeOffset.UtcNow, "OK")));
        public Task<ApiResult<ServerRestartStatus>> GetRestartStatusAsync(CancellationToken ct = default) =>
            Task.FromResult(ApiResult<ServerRestartStatus>.Success(new ServerRestartStatus(false, false, null, null, "Supervisor not configured.")));
        public Task<ApiResult<ServerRestartResult>> RequestSafeRestartAsync(SafeRestartRequest request, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<ServerRestartResult>.Failure(new ApiError(ApiErrorKind.Validation, "Not configured")));
        public Task<ApiResult<IReadOnlyList<SecurityAuditEntryResponse>>> GetRecentAuditAsync(int limit = 100, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<IReadOnlyList<SecurityAuditEntryResponse>>.Success([]));
    }

    private sealed class StubProvisioningApiClient(IReadOnlyList<ProvisionedInstanceResponse> instances) : IProvisioningApiClient
    {
        public Task<ApiResult<IReadOnlyList<ComputeProviderCapabilityMetadata>>> ListProvidersAsync(CancellationToken ct = default) =>
            Task.FromResult(ApiResult<IReadOnlyList<ComputeProviderCapabilityMetadata>>.Success([]));
        public Task<ApiResult<ProvisionedInstanceResponse>> ProvisionAsync(ProvisionInferenceRequest request, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<ProvisionedInstanceResponse>.Success(instances[0]));
        public Task<ApiResult<IReadOnlyList<ProvisionedInstanceResponse>>> ListInstancesAsync(bool includeArchived = false, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<IReadOnlyList<ProvisionedInstanceResponse>>.Success(instances));
        public Task<ApiResult<IReadOnlyList<ProvisionedInstanceResponse>>> ListActiveInstancesAsync(CancellationToken ct = default) =>
            Task.FromResult(ApiResult<IReadOnlyList<ProvisionedInstanceResponse>>.Success(instances));
        public Task<ApiResult<ProvisionedInstanceResponse>> GetInstanceAsync(Guid instanceId, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<ProvisionedInstanceResponse>.Success(instances[0]));
        public Task<ApiResult<ColabNotebookStatusResponse>> GetColabStatusAsync(Guid instanceId, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<ColabNotebookStatusResponse>.Failure(new ApiError(ApiErrorKind.NotFound, "None")));
        public Task<ApiResult<CurrentInferenceEndpointResponse>> GetCurrentEndpointAsync(CancellationToken ct = default) =>
            Task.FromResult(ApiResult<CurrentInferenceEndpointResponse>.Failure(new ApiError(ApiErrorKind.NotFound, "None")));
        public Task<ApiResult<AggregateInferenceHealthReport>> CheckHealthAsync(CancellationToken ct = default) =>
            Task.FromResult(ApiResult<AggregateInferenceHealthReport>.Failure(new ApiError(ApiErrorKind.NotFound, "None")));
        public Task<ApiResult<AggregateInferenceHealthReport>> GetLatestHealthAsync(CancellationToken ct = default) =>
            Task.FromResult(ApiResult<AggregateInferenceHealthReport>.Failure(new ApiError(ApiErrorKind.NotFound, "None")));
        public Task<ApiResult<InferenceInstanceHealthReport>> CheckInstanceHealthAsync(Guid instanceId, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<InferenceInstanceHealthReport>.Failure(new ApiError(ApiErrorKind.NotFound, "None")));
        public Task<ApiResult<ProvisionedInstanceResponse>> TerminateAsync(Guid instanceId, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<ProvisionedInstanceResponse>.Success(instances[0]));
        public Task<ApiResult<ProvisionedInstanceResponse>> RetryAsync(Guid instanceId, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<ProvisionedInstanceResponse>.Success(instances[0]));
        public Task<ApiResult<ProvisionedInstanceResponse>> RefreshEndpointAsync(Guid instanceId, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<ProvisionedInstanceResponse>.Success(instances[0]));
        public Task<ApiResult<ProvisionedInstanceResponse>> ConnectAsync(Guid instanceId, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<ProvisionedInstanceResponse>.Success(instances[0] with { IsConnected = true }));
        public Task<ApiResult<ProvisionedInstanceResponse>> DisconnectAsync(Guid instanceId, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<ProvisionedInstanceResponse>.Success(instances[0] with { IsConnected = false }));
        public Task<ApiResult<ArchiveInstanceResult>> ArchiveAsync(Guid instanceId, bool forceLocalRemoval = false, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<ArchiveInstanceResult>.Success(new ArchiveInstanceResult(instanceId, true, true, "Archived", DateTimeOffset.UtcNow)));
        public Task<ApiResult<ReconcileInstancesReport>> ReconcileAsync(CancellationToken ct = default) =>
            Task.FromResult(ApiResult<ReconcileInstancesReport>.Success(new ReconcileInstancesReport(2, 0, 0, 0, DateTimeOffset.UtcNow, "OK")));
        public Task<ApiResult<AdminConfigurationStatusResponse>> GetAdminConfigurationStatusAsync(string adminKey, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<AdminConfigurationStatusResponse>.Failure(new ApiError(ApiErrorKind.Forbidden, "Disabled")));
        public Task<ApiResult<AdminConfigurationStatusResponse>> UpdateAdminConfigurationAsync(string adminKey, UpdateAdminConfigurationRequest request, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<AdminConfigurationStatusResponse>.Failure(new ApiError(ApiErrorKind.Forbidden, "Disabled")));
    }
}
