using System.Text.Json.Nodes;
using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Manifests;
using AutoMAUI.Server.Application.Manifests.Contracts;
using AutoMAUI.Server.Application.Workflows;
using AutoMAUI.Server.Application.Workflows.Contracts;
using AutoMAUI.Server.Application.Workflows.Executions;
using AutoMAUI.Server.Domain.Workflows;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Integration tests for Stage 08 workflow validation and Elsa execution boundaries:
/// verifies custom action resolution, parameter/constraint enforcement, lifecycle/deprecation/version checks,
/// non-executable MCP declarations, and proof that manifest registration never loads assemblies or executes code.
/// </summary>
public sealed class ManifestWorkflowElsaIntegrationTests
{
    /// <summary>
    /// Verifies that a registered active custom action resolves and validates parameters cleanly,
    /// while missing actions, invalid parameters, unsupported versions, deactivated manifests, and deprecated actions are rejected.
    /// </summary>
    [Fact]
    public async Task WorkflowValidator_ResolvesCustomActionsAndEnforcesContractsLifecycleAndDeprecation()
    {
        await using var factory = new TestServerFactory();
        await using var scope = factory.Services.CreateAsyncScope();
        var registry = scope.ServiceProvider.GetRequiredService<IManifestRegistryService>();
        var validator = scope.ServiceProvider.GetRequiredService<IManifestActionWorkflowValidator>();

        var httpProbeRaw = ManifestValidationTests.LoadFixture("dotnet-nuget-http.manifest.json");
        var regResult = await registry.RegisterAsync(new RegisterManifestCommand(httpProbeRaw));
        Assert.True(regResult.IsSuccess);

        // 1. Valid custom action step (declarative validation mode -> valid).
        var validStep = new WorkflowStep(
            "step-1",
            "http.health-probe",
            "Probe API",
            new Dictionary<string, string>
            {
                ["targetUrl"] = "https://api.example.com/health",
                ["expectedStatus"] = "200"
            });
        var ok = await validator.ValidateStepsAsync([validStep], requireExecutionReadiness: false);
        Assert.True(ok.IsValid, string.Join("; ", ok.Errors.Select(e => $"{e.Code}:{e.Message}")));

        // 2. Execution readiness mode blocks execution because no package/adapter is installed or authorized.
        var blockedForExec = await validator.ValidateStepsAsync([validStep], requireExecutionReadiness: true);
        Assert.False(blockedForExec.IsValid);
        Assert.Contains(blockedForExec.Errors, e => e.Code == "workflow.action.implementation_missing");

        // 3. Invalid parameters (missing required, wrong type, out-of-range, unknown param).
        var badParamStep = new WorkflowStep(
            "step-2",
            "http.health-probe",
            "Bad Probe",
            new Dictionary<string, string>
            {
                ["expectedStatus"] = "999",
                ["unknownArg"] = "evil"
            });
        var badParams = await validator.ValidateStepsAsync([badParamStep], requireExecutionReadiness: false);
        Assert.False(badParams.IsValid);
        Assert.Contains(badParams.Errors, e => e.Code == "workflow.activity.parameter.required");
        Assert.Contains(badParams.Errors, e => e.Code == "workflow.activity.parameter.invalid");
        Assert.Contains(badParams.Errors, e => e.Code == "workflow.activity.parameter.unsupported");

        // 4. Unsupported manifestVersion requested.
        var wrongVersionStep = new WorkflowStep(
            "step-3",
            "http.health-probe",
            "Wrong Version",
            new Dictionary<string, string>
            {
                ["manifestVersion"] = "9.9.9",
                ["targetUrl"] = "https://api.example.com/health"
            });
        var wrongVer = await validator.ValidateStepsAsync([wrongVersionStep], requireExecutionReadiness: false);
        Assert.False(wrongVer.IsValid);
        Assert.Contains(wrongVer.Errors, e => e.Code == "workflow.manifest.version_unsupported");

        // 5. Missing action.
        var missingStep = new WorkflowStep("step-4", "unknown.custom.action", "Missing", new Dictionary<string, string>());
        var missingRes = await validator.ValidateStepsAsync([missingStep], requireExecutionReadiness: false);
        Assert.False(missingRes.IsValid);
        Assert.Contains(missingRes.Errors, e => e.Code == "workflow.action.not_found");

        // 6. Built-in MCP HTTP and STDIO remain non-executable.
        var mcpHttpStep = new WorkflowStep("step-5", "mcp.http", "MCP HTTP", new Dictionary<string, string>());
        var mcpStdioStep = new WorkflowStep("step-6", "mcp.stdio", "MCP STDIO", new Dictionary<string, string>());
        var mcpRes = await validator.ValidateStepsAsync([mcpHttpStep, mcpStdioStep], requireExecutionReadiness: true);
        Assert.False(mcpRes.IsValid);
        Assert.All(mcpRes.Errors, e => Assert.Equal("workflow.activity.not_implemented", e.Code));

        // 7. Deactivated manifest is rejected.
        Assert.True((await registry.DeactivateAsync("remotecodehub.actions.http-probe")).IsSuccess);
        var inactiveRes = await validator.ValidateStepsAsync([validStep], requireExecutionReadiness: false);
        Assert.False(inactiveRes.IsValid);
        Assert.Contains(inactiveRes.Errors, e => e.Code == "workflow.manifest.inactive");

        // 8. Deprecated action is rejected.
        var deprecatedManifest = JsonNode.Parse(ManifestValidationTests.LoadFixture("appium-windows-desktop.manifest.json"))!.AsObject();
        deprecatedManifest["actions"]![0]!["deprecation"] = new JsonObject
        {
            ["isDeprecated"] = true,
            ["deprecatedSinceVersion"] = "1.0.0",
            ["replacementActionId"] = "appium.windows.invoke-control",
            ["message"] = "Use invoke-control instead."
        };
        Assert.True((await registry.RegisterAsync(new RegisterManifestCommand(deprecatedManifest.ToJsonString()))).IsSuccess);

        var depStep = new WorkflowStep(
            "step-7",
            "appium.windows.click-control",
            "Deprecated Click",
            new Dictionary<string, string> { ["automationId"] = "SaveButton" });
        var depRes = await validator.ValidateStepsAsync([depStep], requireExecutionReadiness: false);
        Assert.False(depRes.IsValid);
        Assert.Contains(depRes.Errors, e => e.Code == "workflow.action.deprecated");
    }

    /// <summary>
    /// Proves that registering a custom action manifest never loads any assembly or executes custom code,
    /// and attempting to execute a workflow referencing that custom action through <see cref="IWorkflowExecutionService"/>
    /// is safely blocked before Elsa execution while built-in Elsa workflows continue to execute normally.
    /// </summary>
    [Fact]
    public async Task RegisteringAndExecutingWorkflow_NeverLoadsCustomAssembliesAndPreservesBuiltInElsa()
    {
        await using var factory = new TestServerFactory();
        await using var scope = factory.Services.CreateAsyncScope();
        var registry = scope.ServiceProvider.GetRequiredService<IManifestRegistryService>();
        var workflows = scope.ServiceProvider.GetRequiredService<IWorkflowService>();
        var executions = scope.ServiceProvider.GetRequiredService<IWorkflowExecutionService>();

        var assembliesBefore = AppDomain.CurrentDomain.GetAssemblies()
            .Select(static a => a.FullName)
            .ToHashSet(StringComparer.Ordinal);

        // Register a manifest referencing a non-existent .NET assembly type.
        var raw = ManifestValidationTests.LoadFixture("dotnet-nuget-http.manifest.json");
        var regResult = await registry.RegisterAsync(new RegisterManifestCommand(raw));
        Assert.True(regResult.IsSuccess);

        var assembliesAfter = AppDomain.CurrentDomain.GetAssemblies()
            .Select(static a => a.FullName)
            .ToHashSet(StringComparer.Ordinal);

        Assert.DoesNotContain(assembliesAfter, name => name is not null && name.Contains("HttpProbe", StringComparison.OrdinalIgnoreCase));
        Assert.Subset(assembliesBefore, assembliesAfter);

        // Create and activate a workflow referencing the registered custom action.
        var customWf = await workflows.CreateAsync(new CreateWorkflowCommand(
            "Custom Action Workflow",
            "References registered custom action.",
            [
                new WorkflowStepInput("s1", "http.health-probe", "Probe", new Dictionary<string, string>
                {
                    ["targetUrl"] = "https://api.example.com/health"
                })
            ]));
        Assert.True(customWf.IsSuccess);

        var activated = await workflows.UpdateAsync(new UpdateWorkflowCommand(
            customWf.Value!.Id.Value,
            customWf.Value.Name,
            customWf.Value.Description,
            WorkflowStatus.Active,
            [
                new WorkflowStepInput("s1", "http.health-probe", "Probe", new Dictionary<string, string>
                {
                    ["targetUrl"] = "https://api.example.com/health"
                })
            ],
            ExpectedRevisionNumber: 1));
        Assert.True(activated.IsSuccess);

        // Starting execution MUST fail validation (implementation/adapter missing) and never run custom code.
        var execAttempt = await executions.StartLatestAsync(customWf.Value.Id.Value);
        Assert.False(execAttempt.IsSuccess);
        Assert.Equal(ApplicationErrorKind.Validation, execAttempt.ErrorKind);
        Assert.Contains(execAttempt.ValidationErrors, e => e.Code == "workflow.action.implementation_missing");

        // Built-in Elsa workflow continues to execute end-to-end.
        var builtInWf = await workflows.CreateAsync(new CreateWorkflowCommand(
            "Built-in Elsa Workflow",
            "Regression check for built-in core.noop.",
            [new WorkflowStepInput("n1", "core.noop", "Noop", new Dictionary<string, string>())]));
        Assert.True(builtInWf.IsSuccess);

        var builtInActive = await workflows.UpdateAsync(new UpdateWorkflowCommand(
            builtInWf.Value!.Id.Value,
            builtInWf.Value.Name,
            builtInWf.Value.Description,
            WorkflowStatus.Active,
            [new WorkflowStepInput("n1", "core.noop", "Noop", new Dictionary<string, string>())],
            ExpectedRevisionNumber: 1));
        Assert.True(builtInActive.IsSuccess);

        var builtInExec = await executions.StartLatestAsync(builtInWf.Value.Id.Value);
        Assert.True(builtInExec.IsSuccess);
        Assert.Equal(WorkflowExecutionStatus.Completed, builtInExec.Value!.Status);
    }
}
