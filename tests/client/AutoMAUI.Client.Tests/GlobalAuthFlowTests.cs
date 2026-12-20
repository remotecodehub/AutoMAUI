using System.Net;
using AutoMAUI.Client.Core.Api.Clients;
using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;
using AutoMAUI.Client.Core.Services;
using AutoMAUI.Client.Shared.Components;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Services;
using Xunit;

namespace AutoMAUI.Client.Tests;

/// <summary>
/// Deterministic tests covering startup session restoration/validation, single-dialog enforcement under
/// concurrent HTTP 401 responses, HTTP 403 separation, API key vs interactive JWT isolation, and
/// <see cref="LoginDialog"/> validation/submission behavior.
/// </summary>
public sealed class GlobalAuthFlowTests
{
    private const string AccessTokenKey = "automaui_auth_access_token";
    private const string ApiKeyKey = "automaui_auth_api_key";

    /// <summary>
    /// Verifies that startup without stored JWT returns <see cref="AuthInitializationState.MissingSession"/>
    /// even when a scoped machine API key is stored (never confusing API keys with interactive user sessions).
    /// </summary>
    [Fact]
    public async Task InitializeSessionAsync_NoJwtWithApiKey_ReturnsMissingSessionAndNotInteractive()
    {
        var store = new InMemorySecretStore(isSupported: true);
        await store.SetAsync(ApiKeyKey, "scoped-api-key-123");
        var session = new AuthSessionService(store);
        var fakeApi = new FakeAuthApiClient();
        var coordinator = new AuthUiCoordinator(session, () => fakeApi);

        var state = await coordinator.InitializeSessionAsync();

        Assert.Equal(AuthInitializationState.MissingSession, state);
        Assert.False(session.HasInteractiveSession);
        Assert.Equal(0, fakeApi.GetMeCalls);
    }

    /// <summary>
    /// Verifies that startup with a valid persisted JWT validates against <c>GET /api/v1/auth/me</c>,
    /// populates <see cref="IAuthSessionService.CurrentUser"/>, and reports <see cref="AuthInitializationState.Authenticated"/>.
    /// </summary>
    [Fact]
    public async Task InitializeSessionAsync_ValidRestoredJwt_ValidatesWithServerAndAuthenticates()
    {
        var store = new InMemorySecretStore(isSupported: true);
        await store.SetAsync(AccessTokenKey, "valid-jwt-token");
        var session = new AuthSessionService(store);
        var fakeApi = new FakeAuthApiClient
        {
            GetMeHandler = _ => Task.FromResult(ApiResult<UserSummary>.Success(
                new UserSummary("u1", "root@automaui.local", "root@automaui.local", true, true, false, false, false, ["Root"], DateTimeOffset.UtcNow, null)))
        };
        var coordinator = new AuthUiCoordinator(session, () => fakeApi);

        var state = await coordinator.InitializeSessionAsync();

        Assert.Equal(AuthInitializationState.Authenticated, state);
        Assert.True(session.HasInteractiveSession);
        Assert.Equal("root@automaui.local", session.Email);
        Assert.Contains("Root", session.Roles);
        Assert.Equal(1, fakeApi.GetMeCalls);
    }

    /// <summary>
    /// Verifies that startup with a rejected JWT (HTTP 401 from <c>/api/v1/auth/me</c>) clears the invalid JWT
    /// while preserving unrelated secrets in <see cref="ISecretStore"/>.
    /// </summary>
    [Fact]
    public async Task InitializeSessionAsync_RejectedJwt_ClearsInvalidJwtWithoutRemovingUnrelatedSecrets()
    {
        var store = new InMemorySecretStore(isSupported: true);
        await store.SetAsync(AccessTokenKey, "stale-jwt-token");
        await store.SetAsync("unrelated_secret", "keep-me");
        var session = new AuthSessionService(store);
        var fakeApi = new FakeAuthApiClient
        {
            GetMeHandler = _ => Task.FromResult(ApiResult<UserSummary>.Failure(
                new ApiError(ApiErrorKind.Unauthorized, "Token rejected.", (int)HttpStatusCode.Unauthorized)))
        };
        var coordinator = new AuthUiCoordinator(session, () => fakeApi);

        var state = await coordinator.InitializeSessionAsync();

        Assert.Equal(AuthInitializationState.RejectedSession, state);
        Assert.False(session.HasInteractiveSession);
        Assert.True(session.IsSessionExpired);
        Assert.Null(await store.GetAsync(AccessTokenKey));
        Assert.Equal("keep-me", await store.GetAsync("unrelated_secret"));
    }

    /// <summary>
    /// Verifies that startup network failures report <see cref="AuthInitializationState.ServerUnavailable"/>
    /// without destroying a locally persisted JWT.
    /// </summary>
    [Fact]
    public async Task InitializeSessionAsync_ServerUnavailable_PreservesStoredToken()
    {
        var store = new InMemorySecretStore(isSupported: true);
        await store.SetAsync(AccessTokenKey, "offline-jwt");
        var session = new AuthSessionService(store);
        var fakeApi = new FakeAuthApiClient
        {
            GetMeHandler = _ => Task.FromResult(ApiResult<UserSummary>.Failure(
                new ApiError(ApiErrorKind.NetworkUnavailable, "Connection refused.")))
        };
        var coordinator = new AuthUiCoordinator(session, () => fakeApi);

        var state = await coordinator.InitializeSessionAsync();

        Assert.Equal(AuthInitializationState.ServerUnavailable, state);
        Assert.Equal("offline-jwt", await store.GetAsync(AccessTokenKey));
    }

    /// <summary>
    /// Verifies single-dialog enforcement: multiple concurrent HTTP 401 responses trigger
    /// <see cref="IAuthUiCoordinator.LoginPromptHandler"/> exactly ONCE (no stacked dialogs).
    /// </summary>
    [Fact]
    public async Task ConcurrentUnauthorizedResponses_OpenOnlyOneLoginDialog()
    {
        var session = new AuthSessionService(new InMemorySecretStore(isSupported: false));
        await session.SetTokenAsync(new AuthTokenResult("expired-jwt", "Bearer", DateTimeOffset.UtcNow.AddMinutes(5), "u1", "u@test.local", ["User"], [], false));
        var coordinator = new AuthUiCoordinator(session, () => new FakeAuthApiClient());

        var dialogOpenCount = 0;
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        coordinator.LoginPromptHandler += async (_, _) =>
        {
            Interlocked.Increment(ref dialogOpenCount);
            return await gate.Task;
        };

        using var handler = new AuthenticatedServerHttpHandler(session, coordinator)
        {
            InnerHandler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized))
        };
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://localhost:5001") };

        // Fire 5 concurrent protected API calls that all return HTTP 401.
        var tasks = Enumerable.Range(0, 5)
            .Select(i => http.GetAsync($"/api/v1/workflows?req={i}"))
            .ToArray();

        await Task.WhenAll(tasks);

        Assert.Equal(1, Volatile.Read(ref dialogOpenCount));
        Assert.True(coordinator.IsPromptOpen);
        Assert.False(session.HasInteractiveSession);

        gate.SetResult(true);
        await Task.Delay(50);
        Assert.False(coordinator.IsPromptOpen);
    }

    /// <summary>
    /// Verifies that HTTP 403 Forbidden (insufficient permissions) does NOT log out the authenticated user,
    /// does NOT clear the JWT, and does NOT trigger the login dialog.
    /// </summary>
    [Fact]
    public async Task ForbiddenResponse_DoesNotLogOutOrTriggerLoginDialog()
    {
        var session = new AuthSessionService(new InMemorySecretStore(isSupported: false));
        await session.SetTokenAsync(new AuthTokenResult("valid-user-jwt", "Bearer", DateTimeOffset.UtcNow.AddHours(1), "u1", "user@test.local", ["User"], [], false));
        var coordinator = new AuthUiCoordinator(session, () => new FakeAuthApiClient());

        var promptCount = 0;
        coordinator.LoginPromptHandler += (_, _) =>
        {
            Interlocked.Increment(ref promptCount);
            return Task.FromResult(false);
        };

        using var handler = new AuthenticatedServerHttpHandler(session, coordinator)
        {
            InnerHandler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.Forbidden))
        };
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://localhost:5001") };

        var response = await http.GetAsync("/api/v1/admin/users");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.True(session.HasInteractiveSession);
        Assert.False(session.IsSessionExpired);
        Assert.Equal("valid-user-jwt", session.GetAccessToken());
        Assert.Equal(0, promptCount);
    }

    /// <summary>
    /// Verifies that <see cref="LoginDialog"/> validates inputs, stays open on invalid credentials,
    /// and closes cleanly only after storing the JWT and loading <c>/api/v1/auth/me</c>.
    /// </summary>
    [Fact]
    public async Task LoginDialog_HandlesValidationInvalidCredentialsAndSuccessfulSignIn()
    {
        await using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.Services.AddMudServices();

        var session = new AuthSessionService(new InMemorySecretStore(isSupported: true));
        var shouldSucceed = false;
        var fakeApi = new FakeAuthApiClient
        {
            LoginHandler = req =>
            {
                if (!shouldSucceed)
                {
                    return Task.FromResult(ApiResult<LoginOutcome>.Failure(
                        new ApiError(ApiErrorKind.Unauthorized, "Invalid email or password.", (int)HttpStatusCode.Unauthorized)));
                }

                return Task.FromResult(ApiResult<LoginOutcome>.Success(
                    new LoginOutcome(false, null, new AuthTokenResult(
                        "fresh-jwt-token", "Bearer", DateTimeOffset.UtcNow.AddHours(1), "root-id", req.Email, ["Root"], [], false))));
            },
            GetMeHandler = _ => Task.FromResult(ApiResult<UserSummary>.Success(
                new UserSummary("root-id", "root@automaui.local", "root@automaui.local", true, true, false, false, false, ["Root"], DateTimeOffset.UtcNow, null)))
        };

        ctx.Services.AddSingleton<IAuthSessionService>(session);
        ctx.Services.AddSingleton<IAuthApiClient>(fakeApi);

        var providerCut = ctx.Render<MudDialogProvider>();
        var dialogService = ctx.Services.GetRequiredService<IDialogService>();

        var dialogRef = await providerCut.InvokeAsync(() =>
            dialogService.ShowAsync<LoginDialog>("Sign in", new DialogParameters<LoginDialog>
            {
                { x => x.ReasonMessage, "Sign in to continue." },
                { x => x.AllowCancel, false }
            }));

        // 1. Empty form -> validation error, dialog remains open.
        await providerCut.Find("[data-testid='login-dialog-submit']").ClickAsync();
        Assert.Contains("valid email", providerCut.Find("[data-testid='login-dialog-error']").TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.False(dialogRef.Result.IsCompleted);

        // 2. Invalid credentials -> server 401 error shown, dialog remains open.
        await providerCut.Find("[data-testid='login-dialog-email']").InputAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "root@automaui.local" });
        await providerCut.Find("[data-testid='login-dialog-password']").InputAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "wrong-pass" });
        await providerCut.Find("[data-testid='login-dialog-submit']").ClickAsync();
        providerCut.WaitForAssertion(() =>
            Assert.Contains("Invalid email or password", providerCut.Find("[data-testid='login-dialog-error']").TextContent, StringComparison.OrdinalIgnoreCase));
        Assert.False(dialogRef.Result.IsCompleted);
        Assert.False(session.HasInteractiveSession);

        // 3. Valid credentials -> JWT stored, GetMe called, dialog closes with Ok(true).
        shouldSucceed = true;
        await providerCut.Find("[data-testid='login-dialog-password']").InputAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "CorrectPass!123" });
        await providerCut.Find("[data-testid='login-dialog-submit']").ClickAsync();

        var dialogResult = await dialogRef.Result;
        Assert.NotNull(dialogResult);
        Assert.False(dialogResult!.Canceled);
        Assert.Equal(true, dialogResult.Data);
        Assert.True(session.HasInteractiveSession);
        Assert.Equal("fresh-jwt-token", session.GetAccessToken());
        Assert.Equal("root@automaui.local", session.Email);
        Assert.Contains("Root", session.Roles);
        Assert.Equal(1, fakeApi.GetMeCalls);
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(handler(request));
    }

    private sealed class FakeAuthApiClient : IAuthApiClient
    {
        public int GetMeCalls { get; private set; }

        public Func<LoginRequest, Task<ApiResult<LoginOutcome>>>? LoginHandler { get; set; }

        public Func<CancellationToken, Task<ApiResult<UserSummary>>>? GetMeHandler { get; set; }

        public Task<ApiResult<LoginOutcome>> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default) =>
            LoginHandler is not null
                ? LoginHandler(request)
                : Task.FromResult(ApiResult<LoginOutcome>.Failure(new ApiError(ApiErrorKind.Unexpected, "Not configured.")));

        public Task<ApiResult<AuthTokenResult>> ConfirmTwoFactorLoginAsync(ConfirmTwoFactorLoginRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult<AuthTokenResult>.Failure(new ApiError(ApiErrorKind.Unexpected, "Not configured.")));

        public Task<ApiResult<UserSummary>> GetMeAsync(CancellationToken cancellationToken = default)
        {
            GetMeCalls++;
            return GetMeHandler is not null
                ? GetMeHandler(cancellationToken)
                : Task.FromResult(ApiResult<UserSummary>.Failure(new ApiError(ApiErrorKind.Unauthorized, "Unauthorized.", (int)HttpStatusCode.Unauthorized)));
        }

        public Task<ApiResult<AuthActionResponse>> ChangePasswordAsync(ChangePasswordRequest request, CancellationToken cancellationToken = default) =>
            throw new NotImplementedException();

        public Task<ApiResult<AuthActionResponse>> RequestTwoFactorActivationAsync(CancellationToken cancellationToken = default) =>
            throw new NotImplementedException();

        public Task<ApiResult<AuthActionResponse>> ConfirmTwoFactorActivationAsync(ConfirmTwoFactorActivationRequest request, CancellationToken cancellationToken = default) =>
            throw new NotImplementedException();

        public Task<ApiResult<AuthActionResponse>> DisableTwoFactorAsync(DisableTwoFactorRequest request, CancellationToken cancellationToken = default) =>
            throw new NotImplementedException();

        public Task<ApiResult<AuthActionResponse>> ForgotPasswordAsync(ForgotPasswordRequest request, CancellationToken cancellationToken = default) =>
            throw new NotImplementedException();

        public Task<ApiResult<AuthActionResponse>> ResetPasswordAsync(ResetPasswordRequest request, CancellationToken cancellationToken = default) =>
            throw new NotImplementedException();
    }
}
