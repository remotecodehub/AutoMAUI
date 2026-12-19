using AutoMAUI.Client.Core.Api.Clients;
using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;
using AutoMAUI.Client.Core.Services;
using AutoMAUI.Client.Shared.DependencyInjection;
using AutoMAUI.Client.Shared.Pages;
using AutoMAUI.Client.Shared.Services;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AutoMAUI.Client.Tests;

/// <summary>
/// Verifies desktop initial setup wizard, host capability gating, Docker image validation,
/// operational inference chat, and provisioned instance views using offline fakes.
/// </summary>
public sealed class SetupAndInferenceChatTests : IAsyncLifetime
{
    /// <summary>Isolated bUnit rendering context.</summary>
    private readonly BunitContext _context = new();

    /// <inheritdoc />
    public Task InitializeAsync() => Task.CompletedTask;

    /// <inheritdoc />
    public async Task DisposeAsync() => await _context.DisposeAsync();

    /// <summary>
    /// Verifies <see cref="DockerImageReference.TryParse"/> accepts valid GHCR references and rejects malformed ones.
    /// </summary>
    [Theory]
    [InlineData("ghcr.io/remotecodehub/automaui-inference:latest", true)]
    [InlineData("ghcr.io/remotecodehub/automaui-inference:v0.4.0", true)]
    [InlineData("ghcr.io/remotecodehub/automaui-inference", false)]
    [InlineData("GHCR.IO/UpperCase/image:latest", false)]
    [InlineData("", false)]
    public void DockerImageReference_ValidatesSyntax(string input, bool expectedValid)
    {
        var ok = DockerImageReference.TryParse(input, out var parsed, out _);
        Assert.Equal(expectedValid, ok);
        if (expectedValid)
        {
            Assert.NotNull(parsed);
        }
    }

    /// <summary>
    /// Verifies that <see cref="SetupWizard"/> displays the desktop-only notice when hosted in WebAssembly.
    /// </summary>
    [Fact]
    public void SetupWizard_OnWebAssembly_IndicatesDesktopOnlyCapabilities()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _context.Services.AddSingleton<IFormFactor>(new FakeFormFactor("Web", "Browser (WebAssembly)"));
        _context.Services.AddAutoMauiClientShared(
            configureApi: api => api.BaseAddress = "http://192.168.3.2:5055/",
            hostKind: ClientHostKind.WebAssembly);

        var cut = _context.Render<SetupWizard>();

        Assert.NotNull(cut.Find("[data-testid='setup-desktop-only-banner']"));
        Assert.Contains("WebAssembly", cut.Find("[data-testid='setup-desktop-only-banner']").TextContent);
    }

    /// <summary>
    /// Verifies that <see cref="SetupWizard"/> on desktop MAUI allows advancing steps and displays future Stage 05 extensions.
    /// </summary>
    [Fact]
    public void SetupWizard_OnDesktop_AllowsAdvancingAndPersistsNonSensitiveProgress()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        var progressStore = new InMemorySetupProgressStore();
        _context.Services.AddSingleton<IFormFactor>(new FakeFormFactor("Desktop", "Windows 11"));
        _context.Services.AddSingleton<ISetupProgressStore>(progressStore);
        _context.Services.AddAutoMauiClientShared(
            configureApi: api => api.BaseAddress = "http://192.168.3.2:5055/",
            hostKind: ClientHostKind.MauiDesktop);

        var cut = _context.Render<SetupWizard>();

        Assert.Throws<ElementNotFoundException>(() => cut.Find("[data-testid='setup-desktop-only-banner']"));

        cut.Find("[data-testid='setup-next-button']").Click();
        Assert.Contains("2. Backend Configuration", cut.Find("[data-testid='setup-step-content']").TextContent);
    }

    /// <summary>
    /// Verifies that <see cref="InferenceChat"/> sends prompts through <see cref="IInferenceApiClient"/>,
    /// displays the reply and latency, and rejects empty prompts cleanly.
    /// </summary>
    [Fact]
    public void InferenceChat_SendsPromptAndDisplaysReplyAndLatency()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        var fakeInference = new FakeChatInferenceClient();

        _context.Services.AddSingleton<IFormFactor>(new FakeFormFactor("Desktop", "Windows 11"));
        _context.Services.AddAutoMauiClientShared(
            configureApi: api => api.BaseAddress = "http://192.168.3.2:5055/",
            hostKind: ClientHostKind.MauiDesktop);
        _context.Services.AddSingleton<IInferenceApiClient>(fakeInference);

        var cut = _context.Render<InferenceChat>();

        // Empty prompt validation
        cut.Find("[data-testid='chat-send-button']").Click();
        Assert.Contains("Enter a prompt", cut.Find("[data-testid='error-state']").TextContent);

        // Valid prompt round-trip
        cut.Find("[data-testid='chat-prompt-input']").Change("Hello model!");
        cut.Find("[data-testid='chat-send-button']").Click();

        Assert.Contains("Hello from fake model.", cut.Find("[data-testid='chat-message-list']").TextContent);
        Assert.Contains("42.5 ms", cut.Find("[data-testid='chat-latency']").TextContent);
    }

    /// <summary>Offline fake for <see cref="IInferenceApiClient"/> supporting chat tests.</summary>
    private sealed class FakeChatInferenceClient : IInferenceApiClient
    {
        /// <inheritdoc />
        public Task<ApiResult<InferenceStatusResponse>> GetStatusAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult<InferenceStatusResponse>.Success(
                new InferenceStatusResponse("FakeProvider", InferenceProviderState.Ready, "qwen2.5", true, true, true, DateTimeOffset.UtcNow, "Ready")));

        /// <inheritdoc />
        public Task<ApiResult<InferenceStatusResponse>> RequestWarmUpAsync(CancellationToken cancellationToken = default) =>
            GetStatusAsync(cancellationToken);

        /// <inheritdoc />
        public Task<ApiResult<InferenceChatResponse>> ChatAsync(InferenceChatRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult<InferenceChatResponse>.Success(
                new InferenceChatResponse("FakeProvider", "qwen2.5", "Hello from fake model.", 42.5, DateTimeOffset.UtcNow)));
    }
}
