using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

namespace AutoSerialization.Tests;

/// <summary>
/// Manages an ephemeral HashiCorp Vault container (hashicorp/vault:latest, Vault 2.2)
/// for integration testing using Testcontainers and Docker.DotNet.
/// Automatically allocates free host ports, verifies health, seeds test secrets, and cleans up.
/// </summary>
public sealed class VaultTestContainer : IAsyncDisposable, IDisposable
{
    private readonly string _rootToken;
    private IContainer? _container;
    private int _hostPort;
    private string _hostname = "127.0.0.1";
    private bool _disposed;

    public Uri EndpointUrl => new($"http://{_hostname}:{_hostPort}");
    public string RootToken => _rootToken;
    public int Port => _hostPort;

    public VaultTestContainer(string? rootToken = null)
    {
        _rootToken = rootToken ?? ("test-token-" + Guid.NewGuid().ToString("N"));
    }

    /// <summary>
    /// Starts the Vault container using Testcontainers, discovers the mapped port, and waits for health check.
    /// </summary>
    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        _container = new ContainerBuilder("hashicorp/vault:latest")
            .WithPortBinding(8200, assignRandomHostPort: true)
            .WithEnvironment("VAULT_DEV_ROOT_TOKEN_ID", _rootToken)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r => r.ForPath("/v1/sys/health").ForPort(8200)))
            .Build();

        await _container.StartAsync(cancellationToken).ConfigureAwait(false);

        _hostPort = _container.GetMappedPublicPort(8200);
        _hostname = _container.Hostname;
    }

    /// <summary>
    /// Writes a synthetic secret to the KV v2 secret engine at the specified path.
    /// </summary>
    public async Task WriteSecretKv2Async(string path, IDictionary<string, string> secretData, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(secretData);

        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        client.DefaultRequestHeaders.Add("X-Vault-Token", _rootToken);

        string cleanPath = path.Trim().TrimStart('/');
        var writeUrl = new Uri(EndpointUrl, $"v1/secret/data/{cleanPath}");

        var payload = new
        {
            data = secretData
        };

        string json = JsonSerializer.Serialize(payload);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");

        using var response = await client.PostAsync(writeUrl, content, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            string respBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            throw new InvalidOperationException($"Failed to write secret to Vault at '{cleanPath}': HTTP {(int)response.StatusCode} ({response.StatusCode}). Response: {respBody}");
        }
    }

    /// <summary>
    /// Checks whether Docker is available and responsive on the host.
    /// </summary>
    public static bool IsDockerAvailable()
    {
        try
        {
            // Testcontainers includes DockerEndpointAuthenticationProvider / DockerClient
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
            // Simple check using docker CLI or Docker.DotNet
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "docker",
                Arguments = "info",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = System.Diagnostics.Process.Start(psi);
            if (proc == null) return false;
            proc.WaitForExit(3000);
            return proc.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (_container != null)
        {
            try
            {
                await _container.DisposeAsync().ConfigureAwait(false);
            }
            catch
            {
                // Suppress errors during cleanup
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (_container != null)
        {
            try
            {
                _container.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
            catch
            {
                // Suppress errors during cleanup
            }
        }
    }
}
