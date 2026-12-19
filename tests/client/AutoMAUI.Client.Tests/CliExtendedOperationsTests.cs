using System.Net;
using System.Net.Http.Json;
using AutoMAUI.Client.Cli;
using AutoMAUI.Client.Core.Api.Clients;
using AutoMAUI.Client.Core.Api.Configuration;
using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Serialization;
using AutoMAUI.Client.Core.Services;
using Xunit;

namespace AutoMAUI.Client.Tests;

/// <summary>
/// Verifies extended CLI Mode B commands (auth, setup, api keys, provider profiles, Colab provisioning,
/// instances, models) as well as secret-argument rejection and non-interactive safety rules.
/// </summary>
public sealed class CliExtendedOperationsTests
{
    private static readonly ServerApiOptions Options = new() { BaseAddress = "http://192.168.3.2:5055/" };

    /// <summary>
    /// Ensures CLI rejects passing secrets as command-line arguments and rejects interactive-only commands in non-interactive mode.
    /// </summary>
    [Fact]
    public async Task Cli_RejectsSecretsInArgumentsAndNonInteractiveMutations()
    {
        var output = new StringWriter();
        var agent = BuildAgent(output, new StringReader(string.Empty), (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));

        Assert.Equal(1, await agent.ExecuteCommandAsync("auth login admin@local secret123", isInteractive: true));
        Assert.Contains("Do not pass credentials", output.ToString(), StringComparison.Ordinal);

        Assert.Equal(1, await agent.ExecuteCommandAsync("auth login", isInteractive: false));
        Assert.Equal(1, await agent.ExecuteCommandAsync("provision", isInteractive: false));
        Assert.Equal(1, await agent.ExecuteCommandAsync($"instances terminate {Guid.NewGuid():D}", isInteractive: false));
        Assert.Equal(1, await agent.ExecuteCommandAsync($"profiles delete {Guid.NewGuid():D}", isInteractive: false));
    }

    /// <summary>
    /// Ensures interactive <c>provision</c> requires an explicit Colab profile GUID and confirmation before calling <c>POST /api/v1/provision</c>.
    /// </summary>
    [Fact]
    public async Task Cli_InteractiveColabProvision_RequiresExplicitProfileAndConfirmation()
    {
        var profileId = Guid.NewGuid();
        var instanceId = Guid.NewGuid();
        var provisionCalls = 0;

        var script = string.Join(Environment.NewLine, [
            "GoogleColab",
            profileId.ToString("D"),
            "Qwen/Qwen2.5-1.5B-Instruct-GGUF",
            "qwen.gguf",
            "colab-session-1",
            "y"
        ]);

        var output = new StringWriter();
        var agent = BuildAgent(output, new StringReader(script), (req, _) =>
        {
            if (req.Method == HttpMethod.Post && req.RequestUri!.AbsolutePath == "/api/v1/provision")
            {
                provisionCalls++;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Created)
                {
                    Content = JsonContent.Create(new ProvisionedInstanceResponse(
                        instanceId, ComputeProviderKind.GoogleColab, "colab-res", "inference",
                        "Qwen/Qwen2.5-1.5B-Instruct-GGUF", "qwen.gguf", "main", "T4", 1, 16, 4096, -1,
                        ProvisioningLifecycleState.Provisioning, null, TunnelMode.CloudflareQuickTunnel, null,
                        "colab-session-1", "Starting", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, null, null, null,
                        false, true, true, null, null, null, null, null, profileId), options: ServerApiJson.DefaultOptions)
                });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        });

        var exitCode = await agent.ExecuteCommandAsync("provision", isInteractive: true);

        Assert.Equal(0, exitCode);
        Assert.Equal(1, provisionCalls);
        Assert.Contains(instanceId.ToString("D"), output.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// Ensures read-only commands (<c>setup status</c>, <c>providers list</c>, <c>models status</c>, <c>profiles list</c>) work cleanly in non-interactive mode.
    /// </summary>
    [Fact]
    public async Task Cli_NonInteractiveReadCommands_ExecuteThroughCoreClients()
    {
        var output = new StringWriter();
        var agent = BuildAgent(output, new StringReader(string.Empty), (req, _) =>
        {
            var path = req.RequestUri!.AbsolutePath;
            if (path == "/api/v1/setup/status")
            {
                return Task.FromResult(Json(new SetupStatusReport("Development", 12, 15, 8, 8, true, DateTimeOffset.UtcNow, [])));
            }

            if (path == "/api/v1/provision/providers")
            {
                return Task.FromResult(Json(new[]
                {
                    new ComputeProviderCapabilityMetadata(ComputeProviderKind.GoogleColab, "Google Colab", "FreeQuotaLimited", "InteractiveNotebook", true, true, true, true, true, [])
                }));
            }

            if (path == "/api/v1/models/status")
            {
                return Task.FromResult(Json(new ModelStatusSnapshot(
                    ModelDownloadState.Configured, "Qwen/Qwen2.5-1.5B-Instruct-GGUF", "qwen.gguf", "main", "/models", "/models/qwen.gguf",
                    true, false, null, 0, null, null, false, null, null, DateTimeOffset.UtcNow, "Configured.")));
            }

            if (path == "/api/v1/provider-profiles")
            {
                return Task.FromResult(Json(new ProviderProfileListResponse([], 0)));
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        });

        Assert.Equal(0, await agent.ExecuteCommandAsync("setup status", isInteractive: false));
        Assert.Equal(0, await agent.ExecuteCommandAsync("providers list", isInteractive: false));
        Assert.Equal(0, await agent.ExecuteCommandAsync("models status", isInteractive: false));
        Assert.Equal(0, await agent.ExecuteCommandAsync("profiles list", isInteractive: false));

        var text = output.ToString();
        Assert.Contains("Operational: True", text, StringComparison.Ordinal);
        Assert.Contains("GoogleColab", text, StringComparison.Ordinal);
        Assert.Contains("Model State: Configured", text, StringComparison.Ordinal);
    }

    private static CliConsoleAgent BuildAgent(
        TextWriter output,
        TextReader input,
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
    {
        var http = new HttpClient(new StubHttpMessageHandler(handler)) { BaseAddress = new Uri(Options.BaseAddress!) };
        var session = new AuthSessionService(new InMemorySecretStore(isSupported: false));
        return new CliConsoleAgent(
            Options,
            new ServerConnectivityService(new ServerHealthApiClient(http, Options), Options),
            new WorkflowsApiClient(http, Options),
            new WorkflowAuthoringApiClient(http, Options),
            new WorkflowExecutionsApiClient(http, Options),
            new InferenceApiClient(http, Options),
            output,
            input,
            new AuthApiClient(http, Options),
            session,
            new SetupApiClient(http, Options),
            new ApiKeysApiClient(http, Options),
            new ProviderProfilesApiClient(http, Options),
            new ProvisioningApiClient(http, Options),
            new ModelsApiClient(http, Options));
    }

    private static HttpResponseMessage Json<T>(T value) =>
        new(HttpStatusCode.OK) { Content = JsonContent.Create(value, options: ServerApiJson.DefaultOptions) };
}
