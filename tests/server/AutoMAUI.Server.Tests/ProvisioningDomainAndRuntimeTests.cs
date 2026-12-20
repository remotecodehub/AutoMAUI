using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Domain.Provisioning;
using AutoMAUI.Server.Infrastructure.Provisioning;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Unit tests for Stage 09.01 provisioning domain lifecycle, Cloudflare Tunnel validation/extraction,
/// portable Docker/runtime script invariants, and <c>scripts/start.sh</c> compatibility.
/// </summary>
public sealed class ProvisioningDomainAndRuntimeTests
{
    /// <summary>
    /// Verifies provisioning lifecycle transitions, stale endpoint tracking, retry eligibility, and termination invariants.
    /// </summary>
    [Fact]
    public void ProvisioningOperation_EnforcesLifecycleTransitionsAndStaleEndpoints()
    {
        var now = new DateTimeOffset(2026, 12, 19, 15, 0, 0, TimeSpan.Zero);
        var op = ProvisioningOperation.Create(
            ComputeProviderKind.RunPod,
            "Qwen/Qwen2.5-1.5B-Instruct-GGUF",
            "qwen2.5-1.5b-instruct-q4_k_m.gguf",
            "main",
            "NVIDIA GeForce RTX 4090",
            1,
            24,
            4096,
            -1,
            TunnelMode.CloudflareQuickTunnel,
            null,
            now);

        Assert.Equal(ProvisioningLifecycleState.Requested, op.State);
        Assert.Equal("inference", op.RuntimeRole);
        Assert.True(op.IsActive);

        op.TransitionTo(ProvisioningLifecycleState.Provisioning, now.AddSeconds(5), providerResourceId: "pod-123");
        op.UpdateEndpoint("https://demo-runpod.trycloudflare.com/", "https://demo-runpod.trycloudflare.com/", now.AddSeconds(10));
        op.MarkReady(now.AddSeconds(15));

        Assert.Equal(ProvisioningLifecycleState.Ready, op.State);
        Assert.Equal("https://demo-runpod.trycloudflare.com", op.InferenceEndpoint);
        Assert.False(op.IsStaleEndpoint);

        op.MarkUnhealthy("TUNNEL_DOWN", "Tunnel disconnected", now.AddSeconds(30), markEndpointStale: true);
        Assert.Equal(ProvisioningLifecycleState.Unhealthy, op.State);
        Assert.True(op.IsStaleEndpoint);

        // Retry allowed from Unhealthy.
        op.PrepareForRetry(now.AddSeconds(40));
        Assert.Equal(ProvisioningLifecycleState.Requested, op.State);

        op.MarkTerminating(now.AddSeconds(50));
        op.MarkTerminated(now.AddSeconds(55));
        Assert.Equal(ProvisioningLifecycleState.Terminated, op.State);
        Assert.False(op.IsActive);
        Assert.True(op.IsStaleEndpoint);
        Assert.NotNull(op.TerminatedAtUtc);

        // Terminated cannot transition to Ready or terminate again.
        Assert.Throws<ProvisioningDomainException>(() => op.MarkTerminating(now.AddSeconds(60)));
        Assert.Throws<ProvisioningDomainException>(() => op.TransitionTo(ProvisioningLifecycleState.Ready, now.AddSeconds(60)));
    }

    /// <summary>
    /// Verifies Cloudflare Quick Tunnel URL extraction and Named Tunnel configuration validation.
    /// </summary>
    [Fact]
    public void CloudflareTunnelHelper_ValidatesQuickAndNamedTunnelModes()
    {
        var quickLog = "2026-12-19 INF | Your quick Tunnel has been created! Visit it at: https://fast-gpu-node-42.trycloudflare.com ";
        Assert.True(CloudflareTunnelHelper.TryExtractQuickTunnelUrl(quickLog, out var extracted));
        Assert.Equal("https://fast-gpu-node-42.trycloudflare.com", extracted);

        Assert.False(CloudflareTunnelHelper.TryExtractQuickTunnelUrl("no tunnel url here", out _));

        // Named tunnel missing token fails.
        var missingToken = new ProvisioningOptions.CloudflareTunnelSettings { TunnelHostname = "llm.automaui.tech" };
        Assert.False(CloudflareTunnelHelper.TryValidateNamedTunnel(missingToken, out _, out var missingErr));
        Assert.Contains("CLOUDFLARE_TUNNEL_TOKEN", missingErr, StringComparison.Ordinal);

        // Named tunnel with HTTP hostname rejected.
        var httpHost = new ProvisioningOptions.CloudflareTunnelSettings { TunnelToken = "tok", TunnelHostname = "http://llm.automaui.tech" };
        Assert.False(CloudflareTunnelHelper.TryValidateNamedTunnel(httpHost, out _, out _));

        // Valid Named Tunnel succeeds and injects environment variables.
        var validNamed = new ProvisioningOptions.CloudflareTunnelSettings
        {
            TunnelToken = "cf-secret-token",
            TunnelName = "automaui-gpu",
            TunnelHostname = "llm.automaui.tech"
        };
        var env = new Dictionary<string, string>();
        Assert.True(CloudflareTunnelHelper.TryApplyTunnelEnvironment(
            TunnelMode.CloudflareNamedTunnel, validNamed, env, out var publicEndpoint, out var err));
        Assert.Null(err);
        Assert.Equal("https://llm.automaui.tech", publicEndpoint);
        Assert.Equal("named", env["AUTOMAI_TUNNEL_MODE"]);
        Assert.Equal("cf-secret-token", env["CLOUDFLARE_TUNNEL_TOKEN"]);
    }

    /// <summary>
    /// Verifies portable Docker image files, runtime scripts, secret-injection hygiene, and <c>scripts/start.sh</c> compatibility.
    /// </summary>
    [Fact]
    public void DockerAndScripts_SatisfyPortableMultiRoleAndSecretHygieneInvariants()
    {
        var root = ResolveRepositoryRoot();

        var dockerfile = File.ReadAllText(Path.Combine(root, "docker", "Dockerfile"));
        Assert.Contains("AS server-build", dockerfile, StringComparison.Ordinal);
        Assert.Contains("AS binary-fetch", dockerfile, StringComparison.Ordinal);
        Assert.Contains("AS runtime", dockerfile, StringComparison.Ordinal);
        Assert.Contains("llama-server", dockerfile, StringComparison.Ordinal);
        Assert.Contains("cloudflared", dockerfile, StringComparison.Ordinal);
        Assert.Contains("AUTOMAI_CONTAINER_ROLE=api", dockerfile, StringComparison.Ordinal);
        Assert.Contains("AUTOMAI_INFERENCE_BACKEND=cuda", dockerfile, StringComparison.Ordinal);
        Assert.Contains("AUTOMAI_SCALAR_ENABLED=false", dockerfile, StringComparison.Ordinal);
        Assert.Contains("HEALTHCHECK", dockerfile, StringComparison.Ordinal);
        Assert.Contains("/health/ready", dockerfile, StringComparison.Ordinal);
        Assert.Contains("COPY docs/server/colab/automaui_gguf_inference.ipynb /app/docs/server/colab/automaui_gguf_inference.ipynb", dockerfile, StringComparison.Ordinal);
        Assert.Contains("COPY docs/server/kaggle/automaui_gguf_inference.ipynb /app/docs/server/kaggle/automaui_gguf_inference.ipynb", dockerfile, StringComparison.Ordinal);
        Assert.Contains("google-colab-cli", dockerfile, StringComparison.Ordinal);
        Assert.Contains("Provisioning__Colab__NotebookPath=/app/docs/server/colab/automaui_gguf_inference.ipynb", dockerfile, StringComparison.Ordinal);
        Assert.DoesNotContain("download-model.sh", dockerfile, StringComparison.Ordinal);
        Assert.DoesNotContain("healthcheck.sh", dockerfile, StringComparison.Ordinal);
        Assert.DoesNotContain("HF_TOKEN=", dockerfile, StringComparison.Ordinal);
        Assert.DoesNotContain("CLOUDFLARE_TUNNEL_TOKEN=", dockerfile, StringComparison.Ordinal);

        var dockerignore = File.ReadAllText(Path.Combine(root, ".dockerignore"));
        Assert.Contains("*.gguf", dockerignore, StringComparison.Ordinal);
        Assert.Contains(".env", dockerignore, StringComparison.Ordinal);

        var entrypoint = File.ReadAllText(Path.Combine(root, "docker", "entrypoint.sh"));
        Assert.Contains("AUTOMAI_CONTAINER_ROLE", entrypoint, StringComparison.Ordinal);
        Assert.Contains("AUTOMAI_INFERENCE_BACKEND", entrypoint, StringComparison.Ordinal);
        Assert.Contains("--validate-config", entrypoint, StringComparison.Ordinal);
        Assert.Contains("nvidia-smi", entrypoint, StringComparison.Ordinal);
        Assert.Contains("AUTOMAI_ALLOW_CPU_FALLBACK", entrypoint, StringComparison.Ordinal);
        Assert.Contains("LLAMA_API_KEY", entrypoint, StringComparison.Ordinal);
        Assert.Contains("TUNNEL_TOKEN", entrypoint, StringComparison.Ordinal);
        Assert.DoesNotContain("--api-key \"$AUTOMAI", entrypoint, StringComparison.Ordinal);
        Assert.DoesNotContain("download-model.sh", entrypoint, StringComparison.Ordinal);
        Assert.DoesNotContain("healthcheck.sh", entrypoint, StringComparison.Ordinal);

        Assert.False(File.Exists(Path.Combine(root, "docker", "download-model.sh")));
        Assert.False(File.Exists(Path.Combine(root, "docker", "healthcheck.sh")));

        // Verify deterministic Colab notebook path resolution & JSON/cell-ID validation.
        var resolvedColabPath = ColabNotebookComputeProvider.ResolveNotebookPath("docs/server/colab/automaui_gguf_inference.ipynb");
        Assert.True(Path.IsPathRooted(resolvedColabPath));
        Assert.True(File.Exists(resolvedColabPath));
        Assert.True(ColabNotebookComputeProvider.TryValidateNotebook(resolvedColabPath, out var notebookError), notebookError);

        var missingResolved = ColabNotebookComputeProvider.ResolveNotebookPath("docs/server/colab/nonexistent_notebook.ipynb");
        Assert.True(Path.IsPathRooted(missingResolved));
        Assert.False(ColabNotebookComputeProvider.TryValidateNotebook(missingResolved, out var missingError));
        Assert.Contains(missingResolved, missingError, StringComparison.Ordinal);

        // Preserve existing scripts/start.sh flags and credential safety.
        var startSh = File.ReadAllText(Path.Combine(root, "scripts", "start.sh"));
        Assert.Contains("--status|-s", startSh, StringComparison.Ordinal);
        Assert.Contains("--reset", startSh, StringComparison.Ordinal);
        Assert.Contains("AUTOMAI_COLAB_ENDPOINT", startSh, StringComparison.Ordinal);
        Assert.Contains("HF_TOKEN and AUTOMAI_COLAB_API_KEY were preserved.", startSh, StringComparison.Ordinal);
    }

    /// <summary>
    /// Resolves the repository root directory by locating <c>AutoMAUI.slnx</c>.
    /// </summary>
    internal static string ResolveRepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AutoMAUI.slnx")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("Unable to locate AutoMAUI repository root.");
    }
}
