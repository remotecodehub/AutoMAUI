using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using AutoMAUI.Server.Domain.Manifests;
using AutoMAUI.Server.Manifests;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// End-to-end HTTP integration tests for <c>/api/v1/manifests</c> endpoints, Problem Details,
/// pagination, version history, lifecycle operations, ownership isolation, and OpenAPI exposure.
/// </summary>
public sealed class ManifestRegistryHttpTests
{
    /// <summary>
    /// JSON serializer options matching the server's enum string serialization.
    /// </summary>
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>
    /// Exercises the full REST lifecycle: validate, register, get, list, update, version history,
    /// availability, deactivate, remove, and conflict/not-found Problem Details.
    /// </summary>
    [Fact]
    public async Task ManifestEndpoints_SupportCompleteLifecycleAndProblemDetails()
    {
        await using var factory = new TestServerFactory();
        using var client = factory.CreateClient();

        var v1Raw = ManifestValidationTests.LoadFixture("dotnet-nuget-http.manifest.json");

        // 1. POST /api/v1/manifests/validate
        var validateResponse = await client.PostAsync(
            "/api/v1/manifests/validate",
            new StringContent(v1Raw, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, validateResponse.StatusCode);
        var validateBody = await validateResponse.Content.ReadFromJsonAsync<ValidateManifestResponse>(JsonOptions);
        Assert.NotNull(validateBody);
        Assert.True(validateBody.IsValid);
        Assert.Equal("1.0.0", validateBody.SchemaVersionUsed);
        Assert.Equal("0.4.0", validateBody.RootManifestVersionUsed);

        // 2. POST /api/v1/manifests -> 201 Created
        var registerResponse = await client.PostAsync(
            "/api/v1/manifests",
            new StringContent(v1Raw, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.Created, registerResponse.StatusCode);
        Assert.NotNull(registerResponse.Headers.Location);
        var created = await registerResponse.Content.ReadFromJsonAsync<ManifestDetailResponse>(JsonOptions);
        Assert.NotNull(created);
        Assert.Equal("remotecodehub.actions.http-probe", created.ManifestId);
        Assert.Equal("1.0.0", created.CurrentVersion);
        Assert.Equal(ManifestLifecycleStatus.Active, created.Status);

        // 3. Duplicate POST -> 409 Conflict ProblemDetails
        var dupResponse = await client.PostAsync(
            "/api/v1/manifests",
            new StringContent(v1Raw, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.Conflict, dupResponse.StatusCode);
        var conflictProblem = await dupResponse.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        Assert.NotNull(conflictProblem);
        Assert.Equal(409, conflictProblem.Status);

        // 4. GET /api/v1/manifests/{manifestId}/availability -> registered=true, installed/adapter/authorized=false
        var availResponse = await client.GetAsync("/api/v1/manifests/remotecodehub.actions.http-probe/availability");
        Assert.Equal(HttpStatusCode.OK, availResponse.StatusCode);
        var avail = await availResponse.Content.ReadFromJsonAsync<ManifestPackageAvailabilityResponse>(JsonOptions);
        Assert.NotNull(avail);
        Assert.True(avail.IsManifestRegistered);
        Assert.True(avail.IsManifestActive);
        Assert.False(avail.IsPackageInstalledOnHost);
        Assert.False(avail.IsExecutionAdapterAvailable);
        Assert.False(avail.IsAuthorizedForExecution);

        // 5. PUT /api/v1/manifests/{manifestId} -> v1.1.0
        var v11Node = JsonNode.Parse(v1Raw)!.AsObject();
        v11Node["version"] = "1.1.0";
        var updateResponse = await client.PutAsync(
            "/api/v1/manifests/remotecodehub.actions.http-probe?expectedConcurrencyVersion=1",
            new StringContent(v11Node.ToJsonString(), Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);
        var updated = await updateResponse.Content.ReadFromJsonAsync<ManifestDetailResponse>(JsonOptions);
        Assert.Equal("1.1.0", updated!.CurrentVersion);
        Assert.Equal(2, updated.VersionCount);

        // 6. GET /api/v1/manifests/{manifestId}/versions & specific version
        var versionsResponse = await client.GetAsync("/api/v1/manifests/remotecodehub.actions.http-probe/versions");
        Assert.Equal(HttpStatusCode.OK, versionsResponse.StatusCode);
        var versions = await versionsResponse.Content.ReadFromJsonAsync<ManifestVersionSummaryResponse[]>(JsonOptions);
        Assert.Equal(["1.0.0", "1.1.0"], versions!.Select(v => v.Version).ToArray());

        var v1DetailResp = await client.GetAsync("/api/v1/manifests/remotecodehub.actions.http-probe/versions/1.0.0");
        Assert.Equal(HttpStatusCode.OK, v1DetailResp.StatusCode);
        var v1Detail = await v1DetailResp.Content.ReadFromJsonAsync<ManifestVersionDetailResponse>(JsonOptions);
        Assert.Equal(v1Raw, v1Detail!.RawManifestJson);
        Assert.Equal("RemoteCodeHub.AutoMAUI.Actions.HttpProbe", v1Detail.Package.PackageId);
        Assert.Contains(v1Detail.Actions.Single().Inputs!, input => input.Name == "expectedStatus" && input.NumericConstraints?.Minimum == 100);
        Assert.Equal("0.2.0", v1Detail.Compatibility?.MinServerVersion);
        Assert.Contains(v1Detail.Dependencies!, dependency => dependency.Id == "Elsa.Workflows.Core");

        // 7. GET /api/v1/manifests with pagination
        var listResp = await client.GetAsync("/api/v1/manifests?page=1&pageSize=10&distributionType=dotnet-nuget");
        Assert.Equal(HttpStatusCode.OK, listResp.StatusCode);
        var list = await listResp.Content.ReadFromJsonAsync<PagedManifestListResponse>(JsonOptions);
        Assert.Equal(1, list!.TotalCount);

        // 8. POST /api/v1/manifests/{manifestId}/deactivate
        var deactivateResp = await client.PostAsync("/api/v1/manifests/remotecodehub.actions.http-probe/deactivate", null);
        Assert.Equal(HttpStatusCode.OK, deactivateResp.StatusCode);
        var deactivated = await deactivateResp.Content.ReadFromJsonAsync<ManifestDetailResponse>(JsonOptions);
        Assert.Equal(ManifestLifecycleStatus.Deactivated, deactivated!.Status);

        // 9. DELETE /api/v1/manifests/{manifestId}
        var deleteResp = await client.DeleteAsync("/api/v1/manifests/remotecodehub.actions.http-probe");
        Assert.Equal(HttpStatusCode.OK, deleteResp.StatusCode);
        var removed = await deleteResp.Content.ReadFromJsonAsync<ManifestDetailResponse>(JsonOptions);
        Assert.Equal(ManifestLifecycleStatus.Removed, removed!.Status);

        // Default GET returns 404 after removal; includeRemoved=true still retrieves audit-preserved record.
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/manifests/remotecodehub.actions.http-probe")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/manifests/remotecodehub.actions.http-probe?includeRemoved=true")).StatusCode);
    }

    /// <summary>
    /// Verifies invalid manifests return HTTP 400 ValidationProblemDetails with structured error codes,
    /// oversized payloads return HTTP 413, and ownership isolation separates tenants via <c>X-AutoMaui-Owner</c>.
    /// </summary>
    [Fact]
    public async Task ManifestEndpoints_EnforceValidationErrorsPayloadLimitsAndOwnerIsolation()
    {
        await using var factory = new TestServerFactory();
        using var client = factory.CreateClient();

        // Invalid manifest -> 400 Bad Request with validationErrors extension.
        var badManifest = JsonNode.Parse(ManifestValidationTests.LoadFixture("dotnet-nuget-http.manifest.json"))!.AsObject();
        badManifest["unknownRootField"] = "nope";
        var badResp = await client.PostAsync(
            "/api/v1/manifests",
            new StringContent(badManifest.ToJsonString(), Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, badResp.StatusCode);
        var badBody = await badResp.Content.ReadAsStringAsync();
        Assert.Contains("MANIFEST_UNKNOWN_FIELD", badBody, StringComparison.Ordinal);

        // Oversized payload -> 413 Payload Too Large.
        var huge = "{\"format\":\"" + new string('a', 70_000) + "\"}";
        var largeResp = await client.PostAsync(
            "/api/v1/manifests",
            new StringContent(huge, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, largeResp.StatusCode);

        // Ownership isolation via X-AutoMaui-Owner header.
        var raw = ManifestValidationTests.LoadFixture("appium-windows-desktop.manifest.json");
        using var reqTenantA = new HttpRequestMessage(HttpMethod.Post, "/api/v1/manifests")
        {
            Content = new StringContent(raw, Encoding.UTF8, "application/json")
        };
        reqTenantA.Headers.Add("X-AutoMaui-Owner", "tenant-a");
        Assert.Equal(HttpStatusCode.Created, (await client.SendAsync(reqTenantA)).StatusCode);

        using var getTenantB = new HttpRequestMessage(HttpMethod.Get, "/api/v1/manifests/remotecodehub.actions.appium-windows-desktop");
        getTenantB.Headers.Add("X-AutoMaui-Owner", "tenant-b");
        Assert.Equal(HttpStatusCode.NotFound, (await client.SendAsync(getTenantB)).StatusCode);
    }

    /// <summary>
    /// Verifies that the OpenAPI document in Development mode exposes all <c>/api/v1/manifests</c> endpoints.
    /// </summary>
    [Fact]
    public async Task OpenApiDocument_DocumentsManifestRegistryEndpoints()
    {
        await using var factory = new TestServerFactory(environmentName: "Development");
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var json = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(json);
        var paths = doc.RootElement.GetProperty("paths");

        Assert.True(paths.TryGetProperty("/api/v1/manifests", out _));
        Assert.True(paths.TryGetProperty("/api/v1/manifests/validate", out _));
        Assert.True(paths.TryGetProperty("/api/v1/manifests/{manifestId}", out _));
        Assert.True(paths.TryGetProperty("/api/v1/manifests/{manifestId}/versions", out _));
        Assert.True(paths.TryGetProperty("/api/v1/manifests/{manifestId}/versions/{version}", out _));
        Assert.True(paths.TryGetProperty("/api/v1/manifests/{manifestId}/deactivate", out _));
        Assert.True(paths.TryGetProperty("/api/v1/manifests/{manifestId}/availability", out _));
    }
}
