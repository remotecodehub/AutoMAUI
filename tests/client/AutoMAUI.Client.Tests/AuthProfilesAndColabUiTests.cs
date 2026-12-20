using AutoMAUI.Client.Core.Api.Clients;
using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;
using AutoMAUI.Client.Core.Services;
using AutoMAUI.Client.Shared.DependencyInjection;
using AutoMAUI.Client.Shared.Pages;
using AutoMAUI.Client.Shared.Services;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MudBlazor;
using Xunit;

namespace AutoMAUI.Client.Tests;

/// <summary>
/// bUnit component tests verifying Account authentication, Setup Status dashboard,
/// multi-account Provider Profiles, and Colab/Instance UI rendering across MAUI and Web hosts.
/// </summary>
public sealed class AuthProfilesAndColabUiTests : IAsyncLifetime
{
    private readonly BunitContext _context = new();

    /// <summary>
    /// Verifies that <see cref="Account"/> discloses browser storage limitations on WebAssembly
    /// and displays the mandatory password-change banner when <c>MustChangePassword</c> is set.
    /// </summary>
    [Fact]
    public async Task AccountPage_OnWebAssembly_ShowsBrowserNoticeAndMustChangePasswordBanner()
    {
        var session = new AuthSessionService(new InMemorySecretStore(isSupported: false));
        await session.SetTokenAsync(new AuthTokenResult(
            "tok", "Bearer", DateTimeOffset.UtcNow.AddHours(1), "u1", "root@automaui.local",
            ["Root"], ["configuration.read"], MustChangePassword: true));

        RegisterShared(ClientHostKind.WebAssembly, session);
        var cut = _context.Render<Account>();

        Assert.NotNull(cut.Find("[data-testid='wasm-storage-notice']"));
        Assert.NotNull(cut.Find("[data-testid='auth-must-change-password-banner']"));
        Assert.Contains("root@automaui.local", cut.Markup, StringComparison.Ordinal);
    }

    /// <summary>
    /// Verifies that <see cref="SetupStatus"/> renders Server setup stages and actionable links.
    /// </summary>
    [Fact]
    public void SetupStatusPage_RendersStagesAndIncompleteConfigurationLinks()
    {
        RegisterShared(ClientHostKind.MauiDesktop);
        var cut = _context.Render<SetupStatus>();

        Assert.NotNull(cut.Find("[data-testid='setup-status-summary']"));
        Assert.Contains("Configuration Incomplete", cut.Markup, StringComparison.Ordinal);
        Assert.NotNull(cut.Find("[data-testid='setup-stage-provider_profiles']"));
    }

    /// <summary>
    /// Verifies that <see cref="ProviderProfiles"/> displays multiple independent Google Colab profiles
    /// and executes explicit profile validation without exposing secrets.
    /// </summary>
    [Fact]
    public async Task ProviderProfilesPage_ListsMultipleColabProfilesAndDisplaysValidationResult()
    {
        var profile1 = Guid.NewGuid();
        var profile2 = Guid.NewGuid();
        var fakeProfiles = new FakeProviderProfilesApiClient(
        [
            new ProviderAccountProfileResponse(profile1, ComputeProviderKind.GoogleColab, "Colab Personal", "personal@gmail.com", true, true, "{}", "env:COLAB_PERSONAL", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null),
            new ProviderAccountProfileResponse(profile2, ComputeProviderKind.GoogleColab, "Colab Secondary", "secondary@gmail.com", true, false, "{}", "env:COLAB_SECONDARY", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null)
        ]);

        RegisterShared(ClientHostKind.MauiDesktop, profilesClient: fakeProfiles);
        var cut = _context.Render<ProviderProfiles>();

        Assert.NotNull(cut.Find("[data-testid='profiles-secret-reference-notice']"));
        Assert.Contains("Colab Personal", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Colab Secondary", cut.Markup, StringComparison.Ordinal);

        await cut.Find($"[data-testid='profile-validate-{profile1:D}']").ClickAsync(new());
        Assert.NotNull(cut.Find($"[data-testid='profile-validation-{profile1:D}']"));
        Assert.Contains("Secret reference present: Yes", cut.Markup, StringComparison.Ordinal);
    }

    /// <summary>
    /// Verifies that <see cref="InferenceInstances"/> distinguishes a completed batch execution without an endpoint
    /// from a ready live inference service.
    /// </summary>
    [Fact]
    public void InferenceInstancesPage_DoesNotPresentCompletedBatchWithoutEndpointAsLiveService()
    {
        var instId = Guid.NewGuid();
        var fakeProvisioning = new FakeProvisioningApiClient(
        [
            new ProvisionedInstanceResponse(
                instId, ComputeProviderKind.GoogleColab, "colab-1", "inference",
                "Qwen/Qwen2.5-1.5B-Instruct-GGUF", "qwen.gguf", "main", "T4", 1, 16, 4096, -1,
                ProvisioningLifecycleState.Completed, null, TunnelMode.None, null,
                "colab-batch", "Completed", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, null, null, null,
                false, false, SupportsLiveInferenceEndpoint: false, ProviderProfileId: Guid.NewGuid())
        ]);

        RegisterShared(ClientHostKind.MauiDesktop, provisioningClient: fakeProvisioning);
        var cut = _context.Render<InferenceInstances>();

        Assert.Contains("Execution completed without exposing a live OpenAI-compatible HTTP inference endpoint.", cut.Markup, StringComparison.Ordinal);
        Assert.NotNull(cut.Find($"[data-testid='colab-status-btn-{instId:D}']"));
    }

    private void RegisterShared(
        ClientHostKind hostKind,
        IAuthSessionService? authSession = null,
        IProviderProfilesApiClient? profilesClient = null,
        IProvisioningApiClient? provisioningClient = null)
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _context.Services.AddSingleton<IFormFactor, FakeFormFactor>();
        _context.Services.AddAutoMauiClientShared(hostKind: hostKind);

        if (authSession is not null)
        {
            _context.Services.Replace(ServiceDescriptor.Singleton(authSession));
        }

        _context.Services.Replace(ServiceDescriptor.Singleton<IAuthApiClient>(new FakeAuthApiClient()));
        _context.Services.Replace(ServiceDescriptor.Singleton<ISetupApiClient>(new FakeSetupApiClient()));
        _context.Services.Replace(ServiceDescriptor.Singleton<IProviderProfilesApiClient>(profilesClient ?? new FakeProviderProfilesApiClient([])));
        _context.Services.Replace(ServiceDescriptor.Singleton<IProvisioningApiClient>(provisioningClient ?? new FakeProvisioningApiClient([])));
    }

    /// <inheritdoc />
    public Task InitializeAsync() => Task.CompletedTask;

    /// <inheritdoc />
    public Task DisposeAsync() => _context.DisposeAsync().AsTask();

    private sealed class FakeAuthApiClient : IAuthApiClient
    {
        public Task<ApiResult<LoginOutcome>> LoginAsync(LoginRequest request, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<LoginOutcome>.Success(new LoginOutcome(false)));
        public Task<ApiResult<AuthTokenResult>> ConfirmTwoFactorLoginAsync(ConfirmTwoFactorLoginRequest request, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<AuthTokenResult>.Failure(new ApiError(ApiErrorKind.Validation, "Invalid code")));
        public Task<ApiResult<UserSummary>> GetMeAsync(CancellationToken ct = default) =>
            Task.FromResult(ApiResult<UserSummary>.Success(new UserSummary("u1", "root@automaui.local", "Root", true, false, true, true, true, ["Root"], DateTimeOffset.UtcNow, null)));
        public Task<ApiResult<AuthActionResponse>> ChangePasswordAsync(ChangePasswordRequest request, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<AuthActionResponse>.Success(new AuthActionResponse(Changed: true, MustChangePassword: false)));
        public Task<ApiResult<AuthActionResponse>> RequestTwoFactorActivationAsync(CancellationToken ct = default) =>
            Task.FromResult(ApiResult<AuthActionResponse>.Success(new AuthActionResponse(Sent: true)));
        public Task<ApiResult<AuthActionResponse>> ConfirmTwoFactorActivationAsync(ConfirmTwoFactorActivationRequest request, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<AuthActionResponse>.Success(new AuthActionResponse(TwoFactorEnabled: true)));
        public Task<ApiResult<AuthActionResponse>> DisableTwoFactorAsync(DisableTwoFactorRequest request, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<AuthActionResponse>.Success(new AuthActionResponse(TwoFactorEnabled: false)));
        public Task<ApiResult<AuthActionResponse>> ForgotPasswordAsync(ForgotPasswordRequest request, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<AuthActionResponse>.Success(new AuthActionResponse(Message: "Sent")));
        public Task<ApiResult<AuthActionResponse>> ResetPasswordAsync(ResetPasswordRequest request, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<AuthActionResponse>.Success(new AuthActionResponse(Reset: true)));
    }

    private sealed class FakeSetupApiClient : ISetupApiClient
    {
        public Task<ApiResult<SetupStatusReport>> GetStatusAsync(CancellationToken ct = default) =>
            Task.FromResult(ApiResult<SetupStatusReport>.Success(new SetupStatusReport(
                "Development", 8, 15, 6, 8, false, DateTimeOffset.UtcNow,
                [new SetupStageStatus(11, "provider_profiles", "Configure Provider Profiles", false, false, "Optional", "Add a Colab or GPU profile.")])));
    }

    private sealed class FakeProviderProfilesApiClient(IReadOnlyList<ProviderAccountProfileResponse> items) : IProviderProfilesApiClient
    {
        public Task<ApiResult<ProviderProfileListResponse>> ListAsync(ComputeProviderKind? provider = null, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<ProviderProfileListResponse>.Success(new ProviderProfileListResponse(items, items.Count)));
        public Task<ApiResult<ProviderAccountProfileResponse>> GetAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<ProviderAccountProfileResponse>.Success(items.First(p => p.Id == id)));
        public Task<ApiResult<ProviderAccountProfileResponse>> CreateAsync(CreateProviderProfileRequest request, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<ProviderAccountProfileResponse>.Success(items[0]));
        public Task<ApiResult<ProviderAccountProfileResponse>> UpdateAsync(Guid id, UpdateProviderProfileRequest request, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<ProviderAccountProfileResponse>.Success(items[0]));
        public Task<ApiResult<ProviderAccountProfileResponse>> SetDefaultAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<ProviderAccountProfileResponse>.Success(items[0]));
        public Task<ApiResult<ProviderProfileValidationResult>> ValidateAsync(Guid id, bool verifyWithProvider = false, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<ProviderProfileValidationResult>.Success(
                new ProviderProfileValidationResult(id, ComputeProviderKind.GoogleColab, "Colab Personal", true, true, "OK", DateTimeOffset.UtcNow)));
        public Task<ApiResult<bool>> DeleteAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<bool>.Success(true));
    }

    private sealed class FakeProvisioningApiClient(IReadOnlyList<ProvisionedInstanceResponse> instances) : IProvisioningApiClient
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
            Task.FromResult(ApiResult<ColabNotebookStatusResponse>.Success(
                new ColabNotebookStatusResponse(instanceId, false, ProvisioningLifecycleState.Completed, null, null, "Completed", "Finished.")));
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
            Task.FromResult(ApiResult<ArchiveInstanceResult>.Success(new ArchiveInstanceResult(instanceId, true, true, "Archived.", DateTimeOffset.UtcNow)));
        public Task<ApiResult<ReconcileInstancesReport>> ReconcileAsync(CancellationToken ct = default) =>
            Task.FromResult(ApiResult<ReconcileInstancesReport>.Success(new ReconcileInstancesReport(instances.Count, 0, 0, 0, DateTimeOffset.UtcNow, "Reconciled.")));
        public Task<ApiResult<AdminConfigurationStatusResponse>> GetAdminConfigurationStatusAsync(string adminKey, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<AdminConfigurationStatusResponse>.Failure(new ApiError(ApiErrorKind.Forbidden, "Disabled")));
        public Task<ApiResult<AdminConfigurationStatusResponse>> UpdateAdminConfigurationAsync(string adminKey, UpdateAdminConfigurationRequest request, CancellationToken ct = default) =>
            Task.FromResult(ApiResult<AdminConfigurationStatusResponse>.Failure(new ApiError(ApiErrorKind.Forbidden, "Disabled")));
    }
}
