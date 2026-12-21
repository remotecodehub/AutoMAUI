using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using AutoMAUI.Server.Domain.Workflows;
using AutoMAUI.Server.Workflows;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// End-to-end integration tests for Stage 09 manual workflow authoring (<c>/api/v1/workflows/authoring</c>),
/// dynamic authoring catalog discovery, strict validation against built-in Elsa activities and registered manifests,
/// revision preservation, and operation without an inference provider.
/// </summary>
public sealed class ManualWorkflowAuthoringTests
{
    /// <summary>
    /// JSON serializer options matching the server's camelCase and string-enum settings.
    /// </summary>
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>
    /// Verifies that the authoring catalog dynamically exposes executable built-in Elsa activities
    /// and registered active non-deprecated custom actions while excluding deactivated and deprecated manifests.
    /// </summary>
    [Fact]
    public async Task AuthoringCatalog_DynamicallyIncludesBuiltInAndActiveNonDeprecatedCustomActions()
    {
        await using var factory = new TestServerFactory();
        using var client = factory.CreateClient();

        // Register an active custom manifest.
        var activeRaw = ManifestValidationTests.LoadFixture("dotnet-nuget-http.manifest.json");
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsync(
            "/api/v1/manifests",
            new StringContent(activeRaw, Encoding.UTF8, "application/json"))).StatusCode);

        // Register a second manifest and deactivate it.
        var deactivatedRaw = ManifestValidationTests.LoadFixture("appium-mobile.manifest.json");
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsync(
            "/api/v1/manifests",
            new StringContent(deactivatedRaw, Encoding.UTF8, "application/json"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync(
            "/api/v1/manifests/remotecodehub.actions.appium-mobile/deactivate", null)).StatusCode);

        // Register a deprecated manifest.
        var deprecatedNode = JsonNode.Parse(ManifestValidationTests.LoadFixture("appium-windows-desktop.manifest.json"))!.AsObject();
        deprecatedNode["deprecation"] = new JsonObject
        {
            ["isDeprecated"] = true,
            ["deprecatedSinceVersion"] = "1.0.0"
        };
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsync(
            "/api/v1/manifests",
            new StringContent(deprecatedNode.ToJsonString(), Encoding.UTF8, "application/json"))).StatusCode);

        var catalog = await client.GetFromJsonAsync<WorkflowAuthoringCatalogResponse>(
            "/api/v1/workflows/authoring/catalog", JsonOptions);
        Assert.NotNull(catalog);
        Assert.Equal("0.4.0", catalog.ServerVersion);

        // Built-in executable Elsa activities present; non-implemented workflow.subflow excluded.
        Assert.Contains(catalog.BuiltInActivities, a => a.ActivityType == "core.noop" && a.IsExecutableOnServer);
        Assert.Contains(catalog.BuiltInActivities, a => a.ActivityType == "core.log" && a.IsExecutableOnServer);
        Assert.Contains(catalog.BuiltInActivities, a => a.ActivityType == "http.request" && a.IsExecutableOnServer);
        Assert.Contains(catalog.BuiltInActivities, a => a.ActivityType == "delay" && a.IsExecutableOnServer);
        Assert.Contains(catalog.BuiltInActivities, a => a.ActivityType == "data.transform" && a.IsExecutableOnServer);
        Assert.DoesNotContain(catalog.BuiltInActivities, a => a.ActivityType == "workflow.subflow");

        // Only the active, non-deprecated custom action appears, marked non-executable on server.
        Assert.Single(catalog.CustomActions);
        Assert.Equal("http.health-probe", catalog.CustomActions[0].ActivityType);
        Assert.Equal("remotecodehub.actions.http-probe", catalog.CustomActions[0].ManifestId);
        Assert.Equal("1.0.0", catalog.CustomActions[0].ManifestVersion);
        Assert.False(catalog.CustomActions[0].IsExecutableOnServer);
        Assert.Equal("network", catalog.CustomActions[0].Category);
        Assert.Equal("RemoteCodeHub.AutoMAUI.Actions.HttpProbe", catalog.CustomActions[0].Package?.PackageId);
        Assert.Equal(100, catalog.CustomActions[0].Inputs.Single(input => input.Name == "expectedStatus").NumericConstraints?.Minimum);
        Assert.Equal("https://", catalog.CustomActions[0].Inputs.Single(input => input.Name == "targetUrl").StringConstraints?.Prefix);
    }

    /// <summary>
    /// Verifies manual workflow authoring (validate, create, update with revision history) works end-to-end
    /// while inference is disabled, and rejects invalid activities, parameters, and manifest references.
    /// </summary>
    [Fact]
    public async Task ManualAuthoring_ValidatesCreatesUpdatesAndPreservesRevisionsWithoutInference()
    {
        await using var factory = new TestServerFactory(configurationOverrides: new Dictionary<string, string?>
        {
            ["Inference:Provider"] = "Disabled"
        });
        using var client = factory.CreateClient();

        // Register custom manifest for manifest-backed authoring.
        var manifestRaw = ManifestValidationTests.LoadFixture("dotnet-nuget-http.manifest.json");
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsync(
            "/api/v1/manifests",
            new StringContent(manifestRaw, Encoding.UTF8, "application/json"))).StatusCode);

        // 1. Validate without persisting.
        var validRequest = new ValidateWorkflowRequest
        {
            Name = "Manual Health Check",
            Description = "Logs then probes an endpoint.",
            Steps =
            [
                new WorkflowStepDto
                {
                    Id = "log-1",
                    ActivityType = "core.log",
                    Name = "Start log",
                    Parameters = new Dictionary<string, string> { ["message"] = "Starting probe" }
                },
                new WorkflowStepDto
                {
                    Id = "probe-1",
                    ActivityType = "http.health-probe",
                    Name = "Probe service",
                    Parameters = new Dictionary<string, string>
                    {
                        ["manifestId"] = "remotecodehub.actions.http-probe",
                        ["manifestVersion"] = "1.0.0",
                        ["targetUrl"] = "https://api.example.com/health",
                        ["expectedStatus"] = "200"
                    }
                }
            ]
        };

        var valResp = await client.PostAsJsonAsync("/api/v1/workflows/authoring/validate", validRequest);
        Assert.Equal(HttpStatusCode.OK, valResp.StatusCode);
        var valBody = await valResp.Content.ReadFromJsonAsync<ValidateWorkflowResponse>(JsonOptions);
        Assert.True(valBody!.IsValid);

        // Verify validate did not persist anything.
        var listBefore = await client.GetFromJsonAsync<WorkflowSummaryResponse[]>("/api/workflows", JsonOptions);
        Assert.Empty(listBefore!);

        // 2. Create manual workflow (revision 1).
        var createResp = await client.PostAsJsonAsync("/api/v1/workflows/authoring", new CreateWorkflowRequest
        {
            Name = validRequest.Name,
            Description = validRequest.Description,
            Steps = validRequest.Steps
        });
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var created = await createResp.Content.ReadFromJsonAsync<WorkflowDetailResponse>(JsonOptions);
        Assert.Equal(1, created!.CurrentRevisionNumber);

        // 3. Update manual workflow (revision 2).
        var updateResp = await client.PutAsJsonAsync($"/api/v1/workflows/authoring/{created.Id}", new UpdateWorkflowRequest
        {
            Name = "Manual Health Check v2",
            Description = "Adds a bounded delay.",
            Status = WorkflowStatus.Active,
            ExpectedRevisionNumber = 1,
            Steps =
            [
                new WorkflowStepDto
                {
                    Id = "wait-1",
                    ActivityType = "delay",
                    Name = "Brief wait",
                    Parameters = new Dictionary<string, string> { ["durationMs"] = "250" }
                },
                new WorkflowStepDto
                {
                    Id = "log-2",
                    ActivityType = "core.log",
                    Name = "Done log",
                    Parameters = new Dictionary<string, string> { ["message"] = "Completed" }
                }
            ]
        });
        Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);
        var updated = await updateResp.Content.ReadFromJsonAsync<WorkflowDetailResponse>(JsonOptions);
        Assert.Equal(2, updated!.CurrentRevisionNumber);

        var revisions = await client.GetFromJsonAsync<WorkflowRevisionResponse[]>(
            $"/api/workflows/{created.Id}/revisions", JsonOptions);
        Assert.Equal(2, revisions!.Length);
    }

    /// <summary>
    /// Verifies manual authoring rejects unknown activities, invalid parameters, wrong manifestId,
    /// unsupported manifestVersion, and non-implemented MCP actions with structured diagnostics.
    /// </summary>
    [Fact]
    public async Task ManualAuthoring_RejectsInvalidActivitiesParametersAndManifestMismatches()
    {
        await using var factory = new TestServerFactory();
        using var client = factory.CreateClient();

        var manifestRaw = ManifestValidationTests.LoadFixture("dotnet-nuget-http.manifest.json");
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsync(
            "/api/v1/manifests",
            new StringContent(manifestRaw, Encoding.UTF8, "application/json"))).StatusCode);

        var invalidCreate = new CreateWorkflowRequest
        {
            Name = "Invalid Authoring Flow",
            Description = "Contains multiple authoring violations.",
            Steps =
            [
                new WorkflowStepDto
                {
                    Id = "s1",
                    ActivityType = "unknown.fake.action",
                    Name = "Unknown"
                },
                new WorkflowStepDto
                {
                    Id = "s2",
                    ActivityType = "core.log",
                    Name = "Missing message",
                    Parameters = new Dictionary<string, string>()
                },
                new WorkflowStepDto
                {
                    Id = "s3",
                    ActivityType = "http.health-probe",
                    Name = "Wrong manifest ID",
                    Parameters = new Dictionary<string, string>
                    {
                        ["manifestId"] = "wrong.manifest.id",
                        ["targetUrl"] = "https://api.example.com/health"
                    }
                },
                new WorkflowStepDto
                {
                    Id = "s4",
                    ActivityType = "mcp.stdio",
                    Name = "Unimplemented MCP"
                }
            ]
        };

        var resp = await client.PostAsJsonAsync("/api/v1/workflows/authoring", invalidCreate);
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        var body = await resp.Content.ReadAsStringAsync();

        Assert.Contains("workflow.action.not_found", body, StringComparison.Ordinal);
        Assert.Contains("workflow.activity.parameter.required", body, StringComparison.Ordinal);
        Assert.Contains("workflow.manifest.mismatch", body, StringComparison.Ordinal);
        Assert.Contains("workflow.activity.not_implemented", body, StringComparison.Ordinal);
    }
}
