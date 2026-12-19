using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Persistence;
using AutoMAUI.Server.Application.Workflows.Executions;
using AutoMAUI.Server.Application.Workflows.Ports;
using AutoMAUI.Server.Composition;
using AutoMAUI.Server.Domain.Workflows;
using AutoMAUI.Server.Infrastructure.Workflows.Elsa;
using AutoMAUI.Server.Workflows;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Xunit;
using DomainWorkflowStatus = AutoMAUI.Server.Domain.Workflows.WorkflowStatus;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Verifies <c>http.request</c> security policies, resource limits, redirect revalidation, timeouts, and end-to-end execution.
/// </summary>
public sealed class HttpActivityTests : IDisposable
{
    /// <summary>
    /// Shared JSON options matching the server's camelCase and string-enum configuration.
    /// </summary>
    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();

    /// <summary>
    /// Temporary SQLite files created during tests for cleanup.
    /// </summary>
    private readonly List<string> _tempFiles = [];

    /// <summary>
    /// Ensures default HTTP policy denies all hosts, enforces HTTPS, rejects embedded credentials, and rejects forbidden headers.
    /// </summary>
    [Fact]
    public void DestinationPolicy_EnforcesAllowlistHttpsCredentialsAndForbiddenHeaders()
    {
        var defaultPolicy = new HttpDestinationPolicy(
            Options.Create(new HttpActivityOptions()),
            new StubHostAddressResolver(new Dictionary<string, IPAddress[]>()));

        Assert.False(defaultPolicy.TryValidateUri("https://api.example.com/data", out _, out _));

        var configuredPolicy = new HttpDestinationPolicy(
            Options.Create(new HttpActivityOptions
            {
                AllowedHosts = ["api.example.com"],
                RequireHttps = true
            }),
            new StubHostAddressResolver(new Dictionary<string, IPAddress[]>()));

        Assert.True(configuredPolicy.TryValidateUri("https://api.example.com/v1/items", out _, out _));
        Assert.False(configuredPolicy.TryValidateUri("http://api.example.com/v1/items", out _, out _));
        Assert.False(configuredPolicy.TryValidateUri("ftp://api.example.com/file", out _, out _));
        Assert.False(configuredPolicy.TryValidateUri("not-a-uri", out _, out _));
        Assert.False(configuredPolicy.TryValidateUri("https://user:secret@api.example.com/v1", out _, out _));
        Assert.False(configuredPolicy.TryValidateUri("https://evil.example.net/v1", out _, out _));

        Assert.True(configuredPolicy.TryValidateHeader("Accept", "application/json", out _));
        Assert.False(configuredPolicy.TryValidateHeader("Authorization", "Bearer secret", out _));
        Assert.False(configuredPolicy.TryValidateHeader("Cookie", "sid=123", out _));
        Assert.False(configuredPolicy.TryValidateHeader("Host", "spoofed.local", out _));
        Assert.False(configuredPolicy.TryValidateHeader("X-Custom-Disallowed", "1", out _));
        Assert.False(configuredPolicy.TryValidateHeader("Accept", "bad\r\nInjected: 1", out _));
    }

    /// <summary>
    /// Ensures loopback, private, link-local, multicast, CGNAT, and IPv4-mapped loopback addresses are rejected.
    /// </summary>
    /// <param name="ipText">The prohibited IP address string.</param>
    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("10.0.0.5")]
    [InlineData("172.16.10.1")]
    [InlineData("192.168.1.25")]
    [InlineData("169.254.169.254")]
    [InlineData("100.64.0.1")]
    [InlineData("224.0.0.1")]
    [InlineData("0.0.0.0")]
    [InlineData("::1")]
    [InlineData("fe80::1")]
    [InlineData("fc00::1")]
    [InlineData("::ffff:127.0.0.1")]
    public async Task DestinationPolicy_RejectsProhibitedIpDestinations(string ipText)
    {
        var ip = IPAddress.Parse(ipText);
        Assert.True(HttpDestinationPolicy.IsProhibitedIpAddress(ip));

        var policy = new HttpDestinationPolicy(
            Options.Create(new HttpActivityOptions
            {
                AllowedHosts = ["rebind.example.com"],
                RequireHttps = true,
                AllowPrivateNetworkAddresses = false
            }),
            new StubHostAddressResolver(new Dictionary<string, IPAddress[]>(StringComparer.OrdinalIgnoreCase)
            {
                ["rebind.example.com"] = [ip]
            }));

        var exception = await Assert.ThrowsAsync<WorkflowActivityExecutionException>(
            () => policy.ValidateAndResolveAsync(new Uri("https://rebind.example.com/resource")));

        Assert.Contains("prohibited", exception.SafeMessage, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Ensures startup options validation rejects wildcard hosts, sensitive headers, and inverted timeout bounds.
    /// </summary>
    [Fact]
    public void HttpActivityOptionsValidator_RejectsUnsafeConfiguration()
    {
        var validator = new HttpActivityOptionsValidator();

        var result = validator.Validate(null, new HttpActivityOptions
        {
            AllowedHosts = ["*.example.com"],
            AllowedHeaders = ["Authorization"],
            DefaultTimeoutSeconds = 20,
            MaxTimeoutSeconds = 10
        });

        Assert.True(result.Failed);
        Assert.Equal(3, result.Failures!.Count());
    }

    /// <summary>
    /// Executes a real HTTP request against a controlled local Kestrel server, pipes its JSON body into <c>data.transform</c>, and verifies persisted safe outputs over REST.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task HttpRequestAndDataTransform_AgainstControlledLocalServer_SucceedsAndPersistsSafeMetadata()
    {
        var localBuilder = WebApplication.CreateBuilder();
        localBuilder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var targetApp = localBuilder.Build();
        targetApp.MapGet("/items/42", () => Results.Json(new { item = new { title = "  widget-42  " } }));
        await targetApp.StartAsync();

        var targetBaseUrl = targetApp.Services
            .GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!
            .Addresses.Single();

        await using var factory = new TestServerFactory("Production", new Dictionary<string, string?>
        {
            ["Automation:Http:AllowedHosts:0"] = "127.0.0.1",
            ["Automation:Http:RequireHttps"] = "false",
            ["Automation:Http:AllowPrivateNetworkAddresses"] = "true"
        });

        using var client = factory.CreateClient();

        using var createResponse = await client.PostAsJsonAsync("/api/workflows", new CreateWorkflowRequest
        {
            Name = "Fetch And Extract",
            Steps =
            [
                new WorkflowStepDto
                {
                    Id = "fetch",
                    ActivityType = "http.request",
                    Name = "Fetch item",
                    Parameters = new Dictionary<string, string>
                    {
                        ["method"] = "GET",
                        ["url"] = $"{targetBaseUrl}/items/42",
                        ["headers"] = """{"Accept":"application/json"}"""
                    }
                },
                new WorkflowStepDto
                {
                    Id = "extract",
                    ActivityType = "data.transform",
                    Name = "Select title",
                    Parameters = new Dictionary<string, string>
                    {
                        ["operation"] = "json.select",
                        ["input"] = "{{fetch.body}}",
                        ["propertyPath"] = "item.title",
                        ["outputKey"] = "rawTitle"
                    }
                },
                new WorkflowStepDto
                {
                    Id = "clean",
                    ActivityType = "data.transform",
                    Name = "Trim and uppercase",
                    Parameters = new Dictionary<string, string>
                    {
                        ["operation"] = "trim",
                        ["input"] = "{{rawTitle}}",
                        ["outputKey"] = "cleanTitle"
                    }
                }
            ]
        });
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var created = await createResponse.Content.ReadFromJsonAsync<WorkflowDetailResponse>(JsonOptions);
        Assert.NotNull(created);

        using var activateResponse = await client.PutAsJsonAsync($"/api/workflows/{created.Id}", new UpdateWorkflowRequest
        {
            Name = created.Name,
            Status = DomainWorkflowStatus.Active,
            Steps = created.LatestRevision.Steps
        });
        Assert.Equal(HttpStatusCode.OK, activateResponse.StatusCode);

        using var execResponse = await client.PostAsync($"/api/workflows/{created.Id}/executions", content: null);
        Assert.Equal(HttpStatusCode.Created, execResponse.StatusCode);

        var execution = await execResponse.Content.ReadFromJsonAsync<WorkflowExecutionResponse>(JsonOptions);
        Assert.NotNull(execution);
        Assert.Equal(WorkflowExecutionStatus.Completed, execution.Status);
        Assert.Equal("200", execution.Outputs["fetch.statusCode"]);
        Assert.Equal("true", execution.Outputs["fetch.isSuccess"]);
        Assert.Equal("application/json", execution.Outputs["fetch.contentType"]);
        Assert.False(execution.Outputs.ContainsKey("fetch.body"));
        Assert.Equal("widget-42", execution.Outputs["cleanTitle"]);
    }

    /// <summary>
    /// Ensures redirects to disallowed hosts are blocked while redirects to allowlisted hosts succeed.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task HttpRequestActivity_RevalidatesEveryRedirectDestination()
    {
        var stubHandler = new StubHttpMessageHandler((request, _) =>
        {
            if (request.RequestUri!.AbsolutePath == "/redirect-evil")
            {
                var redirect = new HttpResponseMessage(HttpStatusCode.Found);
                redirect.Headers.Location = new Uri("https://evil.example.net/steal");
                return Task.FromResult(redirect);
            }

            if (request.RequestUri.AbsolutePath == "/redirect-ok")
            {
                var redirect = new HttpResponseMessage(HttpStatusCode.Found);
                redirect.Headers.Location = new Uri("https://api.example.com/final");
                return Task.FromResult(redirect);
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"ok":true}""", Encoding.UTF8, "application/json")
            });
        });

        var okOutcome = await RunSingleHttpStepAsync(
            new Dictionary<string, string>
            {
                ["method"] = "GET",
                ["url"] = "https://api.example.com/redirect-ok"
            },
            stubHandler);
        Assert.Equal(WorkflowExecutionStatus.Completed, okOutcome.Status);
        Assert.Equal("200", okOutcome.Outputs["step-1.statusCode"]);

        var blockedOutcome = await RunSingleHttpStepAsync(
            new Dictionary<string, string>
            {
                ["method"] = "GET",
                ["url"] = "https://api.example.com/redirect-evil"
            },
            stubHandler);
        Assert.Equal(WorkflowExecutionStatus.Failed, blockedOutcome.Status);
        Assert.Contains("allowlist", blockedOutcome.FailureMessage!, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Ensures oversized responses, timeouts, and network failures produce safe Failed execution records.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task HttpRequestActivity_EnforcesResponseSizeLimitTimeoutAndNetworkFailureHandling()
    {
        var oversizedHandler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(new string('x', 500), Encoding.UTF8, "text/plain")
            }));

        var oversizedResult = await RunSingleHttpStepAsync(
            new Dictionary<string, string>
            {
                ["method"] = "GET",
                ["url"] = "https://api.example.com/large"
            },
            oversizedHandler,
            maxResponseBytes: 128);
        Assert.Equal(WorkflowExecutionStatus.Failed, oversizedResult.Status);
        Assert.Contains("maximum allowed size", oversizedResult.FailureMessage!, StringComparison.OrdinalIgnoreCase);

        var timeoutHandler = new StubHttpMessageHandler(async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(10), ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        var timeoutResult = await RunSingleHttpStepAsync(
            new Dictionary<string, string>
            {
                ["method"] = "GET",
                ["url"] = "https://api.example.com/slow",
                ["timeoutSeconds"] = "1"
            },
            timeoutHandler);
        Assert.Equal(WorkflowExecutionStatus.Failed, timeoutResult.Status);
        Assert.Contains("timed out", timeoutResult.FailureMessage!, StringComparison.OrdinalIgnoreCase);

        var networkFailureHandler = new StubHttpMessageHandler((_, _) =>
            throw new HttpRequestException("Low-level socket internal secret"));

        var networkResult = await RunSingleHttpStepAsync(
            new Dictionary<string, string>
            {
                ["method"] = "GET",
                ["url"] = "https://api.example.com/down"
            },
            networkFailureHandler);
        Assert.Equal(WorkflowExecutionStatus.Failed, networkResult.Status);
        Assert.Contains("api.example.com", networkResult.FailureMessage!, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Low-level socket internal secret", networkResult.FailureMessage!, StringComparison.Ordinal);
    }

    /// <summary>
    /// Executes a single active <c>http.request</c> workflow through DI and Elsa using a stub HTTP message handler and public stub DNS address.
    /// </summary>
    /// <param name="parameters">The step parameters.</param>
    /// <param name="handler">The stub HTTP message handler.</param>
    /// <param name="maxResponseBytes">Optional maximum response byte limit.</param>
    /// <returns>The persisted <see cref="WorkflowExecutionRecord"/>.</returns>
    private async Task<WorkflowExecutionRecord> RunSingleHttpStepAsync(
        Dictionary<string, string> parameters,
        HttpMessageHandler handler,
        int maxResponseBytes = 4096)
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"automaui-http-test-{Guid.NewGuid():N}.db");
        _tempFiles.Add(dbPath);

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:ConnectionString"] = $"Data Source={dbPath}",
                ["Automation:Http:AllowedHosts:0"] = "api.example.com",
                ["Automation:Http:RequireHttps"] = "true",
                ["Automation:Http:MaxResponseBodyBytes"] = maxResponseBytes.ToString()
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHostApplicationLifetime, FakeHostApplicationLifetime>();
        services.AddAutoMauiServer(configuration);

        services.RemoveAll<IHostAddressResolver>();
        services.AddSingleton<IHostAddressResolver>(new StubHostAddressResolver(
            new Dictionary<string, IPAddress[]>(StringComparer.OrdinalIgnoreCase)
            {
                ["api.example.com"] = [IPAddress.Parse("93.184.216.34")]
            }));

        services.AddHttpClient(HttpRequestActivity.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => handler);

        await using var provider = services.BuildServiceProvider();
        await using (var initScope = provider.CreateAsyncScope())
        {
            await initScope.ServiceProvider.GetRequiredService<IWorkflowDatabaseInitializer>().InitializeAsync();
        }

        await using var scope = provider.CreateAsyncScope();
        var workflowRepo = scope.ServiceProvider.GetRequiredService<IWorkflowRepository>();
        var executionService = scope.ServiceProvider.GetRequiredService<IWorkflowExecutionService>();

        var now = DateTimeOffset.UtcNow;
        var workflow = WorkflowDefinition.Create(
            $"Http Flow {Guid.NewGuid():N}",
            null,
            [new WorkflowStep("step-1", "http.request", "HTTP step", parameters)],
            now);
        workflow.CreateRevision(workflow.Name, "Active", workflow.LatestRevision.Steps, now, DomainWorkflowStatus.Active);
        await workflowRepo.AddAsync(workflow);

        var result = await executionService.StartLatestAsync(workflow.Id.Value);
        Assert.True(result.IsSuccess);
        return result.Value!;
    }

    /// <summary>
    /// Cleans up temporary SQLite database files created by tests.
    /// </summary>
    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        foreach (var path in _tempFiles)
        {
            if (File.Exists(path))
            {
                try
                {
                    File.Delete(path);
                }
                catch (IOException)
                {
                }
            }
        }
    }

    /// <summary>
    /// Creates serializer options with web defaults and string enum conversion.
    /// </summary>
    /// <returns>The configured <see cref="JsonSerializerOptions"/> instance.</returns>
    private static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }
}
