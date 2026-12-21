using System.Net;
using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Services;
using Xunit;

namespace AutoMAUI.Client.Tests;

/// <summary>Verifies offline-safe public manifest discovery and declarative package compatibility.</summary>
public sealed class ManifestDiscoveryTests
{
    /// <summary>Parses supported public manifest metadata and serves it from cache until explicit refresh.</summary>
    [Fact]
    public async Task PublicManifest_IsCached_AndRefreshesExplicitly()
    {
        var handler = new ManifestHandler(HttpStatusCode.OK, ValidManifestJson);
        var service = new PublicManifestService(new HttpClient(handler));
        var first = await service.GetAsync();
        var cached = await service.GetAsync();
        var refreshed = await service.RefreshAsync();
        Assert.True(first.IsCompatible);
        Assert.True(cached.IsCached);
        Assert.Equal(2, handler.RequestCount);
        Assert.Equal("1.2.3", refreshed.Manifest?.ManifestVersion);
    }

    /// <summary>Reports malformed JSON and offline failures without throwing into application startup.</summary>
    [Theory]
    [InlineData(HttpStatusCode.OK, "not json")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "")]
    public async Task PublicManifest_FailureReturnsDiagnostic(HttpStatusCode statusCode, string body)
    {
        var service = new PublicManifestService(new HttpClient(new ManifestHandler(statusCode, body)));
        var result = await service.GetAsync();
        Assert.False(result.IsCompatible);
        Assert.NotNull(result.Diagnostic);
    }

    /// <summary>Rejects unsupported root schemas.</summary>
    [Fact]
    public async Task PublicManifest_UnsupportedSchemaIsIncompatible()
    {
        var service = new PublicManifestService(new HttpClient(new ManifestHandler(HttpStatusCode.OK,
            ValidManifestJson.Replace("\"schemaVersion\":\"1.0.0\"", "\"schemaVersion\":\"2.0.0\"", StringComparison.Ordinal))));
        Assert.False((await service.GetAsync()).IsCompatible);
    }

    /// <summary>Compares installed Client and Server versions with declared compatibility and update versions.</summary>
    [Fact]
    public async Task PublicManifestCompatibility_ComparesInstalledComponents()
    {
        var service = new PublicManifestService(new HttpClient(new ManifestHandler(HttpStatusCode.OK, ValidManifestJson)));
        var snapshot = await service.GetAsync();
        var report = PublicManifestCompatibility.Evaluate(snapshot, "maui-client", "0.2.0", "0.4.0");
        Assert.True(report.IsCompatible);
        Assert.False(report.ClientUpdateAvailable);
        Assert.False(report.ServerUpdateAvailable);
        Assert.False(PublicManifestCompatibility.IsInRange("1.0.0", ">=0.1.0 <1.0.0"));
    }

    /// <summary>Uses public schema fields, required properties, unknown-field policy, and payload limits.</summary>
    [Fact]
    public async Task CustomManifestValidation_UsesPublicSchemaAndLimits()
    {
        var snapshot = await new PublicManifestService(new HttpClient(new ManifestHandler(HttpStatusCode.OK, ValidManifestJson))).GetAsync();
        var invalid = CustomActionManifestValidator.Validate("{}", snapshot);
        Assert.False(invalid.IsValid);
        Assert.Contains(invalid.Diagnostics, item => item.Code == "MANIFEST_REQUIRED_FIELD_MISSING");
        Assert.Contains(CustomActionManifestValidator.Validate("{\"unexpected\":true}", snapshot).Diagnostics, item => item.Code == "MANIFEST_UNKNOWN_FIELD");
    }

    /// <summary>Prevents browser-hosted or missing implementations from being reported executable.</summary>
    [Fact]
    public void PackageAvailability_SeparatesInstallationCompatibilityAndExecution()
    {
        var package = new ClientPackageMetadata("Example.Tools", "1.0.0", "cli-tool", "native-binary", "client-hosted", ["windows-x64"], [], [], new string('a', 64), true);
        var wasm = ClientPackageCompatibility.Evaluate(package, ClientHostKind.WebAssembly, true, true);
        Assert.Equal(ClientPackageState.Incompatible, wasm.State);
        Assert.False(wasm.IsExecutableOnCurrentHost);
        var desktop = ClientPackageCompatibility.Evaluate(package, ClientHostKind.MauiDesktop, true, true);
        Assert.True(desktop.IsCompatibleWithCurrentHost);
        Assert.False(desktop.IsExecutableOnCurrentHost);
        Assert.Equal(ClientPackageState.UpdateAvailable, ClientPackageCompatibility.Evaluate(package with { Version = "2.0.0" }, ClientHostKind.MauiDesktop, true, true, installedVersion: "1.0.0").State);
    }

    /// <summary>Checks named parameter required, allowed-value, type, unknown-key, and duplicate diagnostics.</summary>
    [Fact]
    public void ParameterValidation_EnforcesDeclaredActionContract()
    {
        var action = new WorkflowAuthoringActionMetadata("sample.action", "Sample", "Description", "CustomManifest", "sample.manifest", "1.0.0", "http-rest", "server-hosted", false,
            [new WorkflowAuthoringParameterMetadata("count", "integer", true, "Count", "2", ["1", "2", "3"], false)], [], []);
        Assert.Empty(WorkflowParameterValidation.Validate(action, [new WorkflowParameterEditorModel { Key = "count", Value = "2" }]));
        var errors = WorkflowParameterValidation.Validate(action, [new WorkflowParameterEditorModel { Key = "typo", Value = "2" }, new WorkflowParameterEditorModel { Key = "count", Value = "many" }, new WorkflowParameterEditorModel { Key = "count", Value = "many" }]);
        Assert.Contains(errors, error => error.Contains("not declared", StringComparison.Ordinal));
        Assert.Contains(errors, error => error.Contains("duplicated", StringComparison.Ordinal));
        Assert.Contains(errors, error => error.Contains("integer", StringComparison.Ordinal));
    }

    /// <summary>Clears old action inputs and applies only new named inputs with their defaults.</summary>
    [Fact]
    public void WorkflowActionSwitch_ReplacesIncompatibleParameters()
    {
        var step = new WorkflowStepEditorModel { ActivityType = "old.action", Name = "Existing" };
        step.Parameters.Add(new WorkflowParameterEditorModel { Key = "oldKey", Value = "stale" });
        var newAction = new WorkflowAuthoringActionMetadata("new.action", "New", "Description", "CustomManifest", "manifest", "2.0.0", "http-rest", "server-hosted", false,
            [new WorkflowAuthoringParameterMetadata("newKey", "string", false, "Input", "\"ready\"", [], false)], [], []);
        step.ApplyActionMetadata(newAction);
        var parameter = Assert.Single(step.Parameters, static item => item.Key == "newKey");
        Assert.Equal("ready", parameter.Value);
        Assert.Contains(step.Parameters, static item => item.Key == "manifestId" && item.Value == "manifest");
        Assert.Contains(step.Parameters, static item => item.Key == "manifestVersion" && item.Value == "2.0.0");
        Assert.Equal("new.action", step.ActivityType);
        Assert.Equal("Existing", step.Name);
    }

    /// <summary>Applies public numeric and safe string constraints before a workflow is submitted.</summary>
    [Fact]
    public void ParameterValidation_EnforcesRangesAndPattern()
    {
        var action = new WorkflowAuthoringActionMetadata("sample.action", "Sample", "Description", "CustomManifest", "sample.manifest", "1.0.0", "http-rest", "server-hosted", false,
            [new WorkflowAuthoringParameterMetadata("count", "integer", true, "Count", null, [], false,
                new WorkflowAuthoringNumericConstraints(1, 10, null, null, 2), null),
             new WorkflowAuthoringParameterMetadata("code", "string", false, "Code", null, [], false, null,
                new WorkflowAuthoringStringConstraints(2, 8, null, "A", null, "^[A-Z]+$"))], [], []);
        var errors = WorkflowParameterValidation.Validate(action,
            [new WorkflowParameterEditorModel { Key = "count", Value = "3" }, new WorkflowParameterEditorModel { Key = "code", Value = "bad" }]);
        Assert.Contains(errors, error => error.Contains("multiple", StringComparison.Ordinal));
        Assert.Contains(errors, error => error.Contains("start with", StringComparison.Ordinal));
        Assert.Contains(errors, error => error.Contains("pattern", StringComparison.Ordinal));
    }

    /// <summary>A deterministic public manifest HTTP response fake.</summary>
    private sealed class ManifestHandler(HttpStatusCode statusCode, string content) : HttpMessageHandler
    {
        /// <summary>Gets the number of HTTP requests received.</summary>
        public int RequestCount { get; private set; }
        /// <inheritdoc />
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestCount++;
            return Task.FromResult(new HttpResponseMessage(statusCode) { Content = new StringContent(content) });
        }
    }

    /// <summary>Minimal public root manifest with the supported built-in components.</summary>
    private const string ValidManifestJson = """{"format":"automaui.root.manifest","schemaVersion":"1.0.0","manifestVersion":"1.2.3","builtInPackage":{"id":"automaui.core","components":[{"id":"server-api","version":"0.4.0","compatibility":{"compatibleClientRange":">=0.1.0 <1.0.0"}},{"id":"maui-client","version":"0.2.0","compatibility":{}},{"id":"web-client","version":"0.2.0","compatibility":{}}]},"manifestValidation":{"format":"automaui.custom-action.manifest","schemaVersion":"1.0.0","supportedSchemaVersions":["1.0.0"],"limits":{"maxPayloadBytes":65536},"customActionManifestSchema":{"type":"object","required":["format"],"properties":{"format":{"const":"automaui.custom-action.manifest"}},"additionalProperties":false}}}""";
}
