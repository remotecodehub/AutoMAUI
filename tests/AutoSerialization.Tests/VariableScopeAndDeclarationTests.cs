using AutoCore;
using Xunit;

namespace AutoSerialization.Tests;

public class VariableScopeAndDeclarationTests
{
    [Theory]
    [InlineData("environment", VariableScope.Environment, VariableLifetime.Run, "environment")]
    [InlineData("env", VariableScope.Environment, VariableLifetime.Run, "environment")]
    [InlineData("package", VariableScope.Package, VariableLifetime.Run, "package")]
    [InlineData("global", VariableScope.Package, VariableLifetime.Run, "package")]
    [InlineData("workflow", VariableScope.Workflow, VariableLifetime.Workflow, "workflow")]
    [InlineData("graph", VariableScope.Workflow, VariableLifetime.Workflow, "workflow")]
    [InlineData("script", VariableScope.Workflow, VariableLifetime.Workflow, "workflow")]
    [InlineData("local", VariableScope.Local, VariableLifetime.Block, "local")]
    [InlineData("node", VariableScope.Local, VariableLifetime.Block, "local")]
    [InlineData("iteration", VariableScope.Local, VariableLifetime.Block, "local")]
    [InlineData("block", VariableScope.Local, VariableLifetime.Block, "local")]
    public void VariableScopes_TryParseAndLifetime_MapsCanonicalValues(
        string rawScope,
        VariableScope expectedScope,
        VariableLifetime expectedLifetime,
        string expectedCanonical)
    {
        bool parsed = VariableScopes.TryParse(rawScope, VariableScope.Package, out var actualScope);

        Assert.True(parsed);
        Assert.Equal(expectedScope, actualScope);
        Assert.Equal(expectedLifetime, VariableScopes.GetLifetime(actualScope));
        Assert.Equal(expectedCanonical, VariableScopes.ToCanonicalString(actualScope));
    }

    [Fact]
    public void VariableScopes_EmptyOrNull_UsesDefaultScope()
    {
        Assert.True(VariableScopes.TryParse(null, VariableScope.Workflow, out var scope1));
        Assert.Equal(VariableScope.Workflow, scope1);

        Assert.True(VariableScopes.TryParse("   ", VariableScope.Package, out var scope2));
        Assert.Equal(VariableScope.Package, scope2);

        Assert.False(VariableScopes.TryParse(" speculative_distributed_scope ", VariableScope.Package, out _));
    }

    [Theory]
    [InlineData(VariableScope.Package, VariableScope.Package, true)]
    [InlineData(VariableScope.Workflow, VariableScope.Package, false)]
    [InlineData(VariableScope.Local, VariableScope.Package, false)]
    [InlineData(VariableScope.Workflow, VariableScope.Workflow, true)]
    [InlineData(VariableScope.Local, VariableScope.Workflow, true)]
    [InlineData(VariableScope.Package, VariableScope.Workflow, false)]
    [InlineData(VariableScope.Local, VariableScope.Local, true)]
    [InlineData(VariableScope.Workflow, VariableScope.Local, false)]
    [InlineData(VariableScope.Environment, VariableScope.Environment, true)]
    [InlineData(VariableScope.Environment, VariableScope.Package, false)]
    public void VariableScopes_IsScopeValidForContainer_EnforcesHierarchyBoundaries(
        VariableScope declaredScope,
        VariableScope containerScope,
        bool expectedValid)
    {
        Assert.Equal(expectedValid, VariableScopes.IsScopeValidForContainer(declaredScope, containerScope));
    }

    [Fact]
    public void ValidateVariableDeclarations_ValidPrimitiveCollectionAndStructuredTypes_Succeeds()
    {
        var registry = new AutomationTypeRegistry();
        registry.RegisterStructuredType(new StructuredTypeDescriptor
        {
            ServiceId = "acme.crm",
            TypeName = "customer",
            TypeId = "service/acme.crm/customer",
            SchemaVersion = "1.0",
            Properties =
            [
                new StructuredTypePropertyDescriptor { Name = "id", Type = AutomationTypeDescriptor.String, IsRequired = true }
            ]
        });

        var declarations = new List<AutomationVariableDeclaration>
        {
            new() { Name = "AppName", Type = "string", DefaultValue = "AutoMAUI", ReadOnly = true },
            new() { Name = "MaxRetries", Type = "int", DefaultValue = 3 },
            new() { Name = "TimeoutMs", Type = "long", DefaultValue = 30000L },
            new() { Name = "Threshold", Type = "double", DefaultValue = 0.95 },
            new() { Name = "IsEnabled", Type = "bool", DefaultValue = true },
            new() { Name = "CreatedAt", Type = "datetime", DefaultValue = "2026-01-15T10:30:00Z" },
            new() { Name = "PayloadBytes", Type = "bytes", DefaultValue = Convert.ToBase64String([1, 2, 3, 4]) },
            new() { Name = "CorrelationId", Type = "guid", DefaultValue = "d2719b1e-1b5f-4b7c-9c12-6217631b1a09" },
            new() { Name = "OptionalNote", Type = "string?", HasExplicitNullDefault = true },
            new() { Name = "Tags", Type = "string[]", DefaultValue = new List<object?> { "alpha", "beta" } },
            new() { Name = "CustomerRecord", Type = "service/acme.crm/customer", DefaultValue = new Dictionary<string, object?> { ["id"] = "cust_1" } },
            new() { Name = "ComputedLabel", Type = "string", InitialExpression = "AppName + \"_v1\"" }
        };

        var result = AutomationVariableValidator.ValidateVariableDeclarations(
            declarations,
            new VariableValidationOptions
            {
                ContainerScope = VariableScope.Package,
                TypeRegistry = registry,
                RequireRegisteredCustomTypes = true
            });

        Assert.True(result.IsValid);
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public void ValidateVariableDeclarations_InvalidIdentifiersAndDuplicates_EmitsVAR001AndVAR002()
    {
        var declarations = new List<AutomationVariableDeclaration>
        {
            new() { Name = "123invalid", Type = "string" },
            new() { Name = "bad-name", Type = "int" },
            new() { Name = "ValidVar", Type = "string", DefaultValue = "first" },
            new() { Name = "validvar", Type = "int", DefaultValue = 2 }
        };

        var result = AutomationVariableValidator.ValidateVariableDeclarations(declarations);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == VariableDiagnosticCodes.InvalidVariableIdentifier);
        Assert.Contains(result.Diagnostics, d => d.Code == VariableDiagnosticCodes.DuplicateVariableInScope);
    }

    [Fact]
    public void ValidateVariableDeclarations_InvalidScopesAndShadowingReadOnlyOuter_EmitsVAR003AndVAR016()
    {
        var outerPackageVars = new List<AutomationVariableDeclaration>
        {
            new() { Name = "ImmutableGlobal", Type = "string", DefaultValue = "locked", ReadOnly = true },
            new() { Name = "MutableGlobal", Type = "int", DefaultValue = 10, ReadOnly = false }
        };

        var workflowVars = new List<AutomationVariableDeclaration>
        {
            new() { Name = "BadContainerScope", Type = "string", Scope = "package" },
            new() { Name = "UnknownScopeName", Type = "string", Scope = "galactic" },
            new() { Name = "ImmutableGlobal", Type = "string", DefaultValue = "attempted_shadow" },
            new() { Name = "MutableGlobal", Type = "int", DefaultValue = 20 }
        };

        var result = AutomationVariableValidator.ValidateVariableDeclarations(
            workflowVars,
            new VariableValidationOptions
            {
                ContainerScope = VariableScope.Workflow,
                OuterPackageVariables = outerPackageVars
            });

        Assert.False(result.IsValid);
        Assert.Equal(2, result.Diagnostics.Count(d => d.Code == VariableDiagnosticCodes.InvalidVariableScope));
        Assert.Single(result.Diagnostics, d => d.Code == VariableDiagnosticCodes.ConflictingVariableDeclaration);
    }

    [Theory]
    [InlineData("void")]
    [InlineData("null")]
    [InlineData("unknown_type_xyz")]
    [InlineData("System.String, System.Private.CoreLib")]
    public void ValidateVariableDeclarations_UnsupportedOrForbiddenTypes_EmitsVAR004(string badType)
    {
        var declarations = new List<AutomationVariableDeclaration>
        {
            new() { Name = "TestVar", Type = badType }
        };

        var result = AutomationVariableValidator.ValidateVariableDeclarations(declarations);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == VariableDiagnosticCodes.UnsupportedVariableType);
    }

    [Fact]
    public void ValidateVariableDeclarations_IncompatibleDefaultValuesAndNullability_EmitsVAR005AndVAR006()
    {
        var declarations = new List<AutomationVariableDeclaration>
        {
            new() { Name = "Count", Type = "int", DefaultValue = "not_an_int" },
            new() { Name = "NonNullText", Type = "string", HasExplicitNullDefault = true },
            new() { Name = "BadGuid", Type = "guid", DefaultValue = "not-a-guid" },
            new() { Name = "BadDate", Type = "datetime", DefaultValue = "not-a-date" },
            new() { Name = "BadBytes", Type = "bytes", DefaultValue = "%%%not-base64%%%" },
            new() { Name = "BadCollection", Type = "int[]", DefaultValue = new List<object?> { 1, "two", 3 } },
            new() { Name = "UnassignedReadOnly", Type = "string", ReadOnly = true },
            new() { Name = "ConflictingSources", Type = "string", EnvironmentVariable = "MY_ENV", InitialExpression = "'hello'" }
        };

        var result = AutomationVariableValidator.ValidateVariableDeclarations(declarations);

        Assert.False(result.IsValid);
        Assert.Equal(6, result.Diagnostics.Count(d => d.Code == VariableDiagnosticCodes.IncompatibleInitialValue));
        Assert.Contains(result.Diagnostics, d => d.Code == VariableDiagnosticCodes.MissingRequiredVariableValue);
        Assert.Contains(result.Diagnostics, d => d.Code == VariableDiagnosticCodes.ConflictingVariableDeclaration);
    }

    [Fact]
    public void ValidateVariableDeclarations_InitialExpressionErrorsAndCircularDependencies_EmitsVAR014AndVAR015()
    {
        var declarations = new List<AutomationVariableDeclaration>
        {
            new() { Name = "CycleA", Type = "int", InitialExpression = "CycleB + 1" },
            new() { Name = "CycleB", Type = "int", InitialExpression = "CycleA + 1" },
            new() { Name = "TypeMismatchExpr", Type = "int", InitialExpression = "\"text_value\"" },
            new() { Name = "UndeclaredRefExpr", Type = "int", InitialExpression = "NonExistentVar + 5" }
        };

        var result = AutomationVariableValidator.ValidateVariableDeclarations(declarations);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == VariableDiagnosticCodes.CircularVariableInitialization);
        Assert.Contains(result.Diagnostics, d => d.Code == VariableDiagnosticCodes.InvalidInitialExpression);
    }

    [Fact]
    public void ManifestGraphAndScriptSerialization_RoundTripVariableDeclarations_PreservesAllIssue4Fields()
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "com.automaui.variables.test",
            Name = "Variables Test Package",
            Version = "1.0.0",
            Entrypoint = new AutomationEntrypoint { Path = "automation/graph.json", Kind = "graph" },
            Environment =
            [
                new AutomationEnvironmentVariableDeclaration
                {
                    Name = "API_TIMEOUT_SECONDS",
                    Type = "int",
                    Required = true,
                    DefaultValue = "30",
                    Description = "Timeout in seconds"
                }
            ],
            Variables =
            [
                new AutomationVariableDeclaration
                {
                    Name = "BaseTimeoutMs",
                    Type = "int",
                    Scope = "package",
                    EnvironmentVariable = "API_TIMEOUT_SECONDS",
                    DefaultValue = 30,
                    Required = true,
                    ReadOnly = true,
                    Description = "Base timeout from environment"
                },
                new AutomationVariableDeclaration
                {
                    Name = "EffectiveTimeoutMs",
                    Type = "int",
                    InitialExpression = "BaseTimeoutMs * 1000"
                },
                new AutomationVariableDeclaration
                {
                    Name = "OptionalToken",
                    Type = "string?",
                    HasExplicitNullDefault = true
                },
                new AutomationVariableDeclaration
                {
                    Name = "AllowedRegions",
                    Type = "string[]",
                    DefaultValue = new List<object?> { "us-east", "eu-west" }
                }
            ]
        };

        string manifestJson = AutomationManifestSerializer.Serialize(manifest);
        var restoredManifest = AutomationManifestSerializer.Deserialize(manifestJson);

        Assert.NotNull(restoredManifest.Environment);
        Assert.Single(restoredManifest.Environment);
        Assert.Equal("API_TIMEOUT_SECONDS", restoredManifest.Environment[0].Name);
        Assert.Equal("int", restoredManifest.Environment[0].Type);
        Assert.True(restoredManifest.Environment[0].Required);
        Assert.Equal("30", restoredManifest.Environment[0].DefaultValue);

        Assert.NotNull(restoredManifest.Variables);
        Assert.Equal(4, restoredManifest.Variables.Count);
        Assert.Equal("BaseTimeoutMs", restoredManifest.Variables[0].Name);
        Assert.Equal("package", restoredManifest.Variables[0].Scope);
        Assert.Equal("API_TIMEOUT_SECONDS", restoredManifest.Variables[0].EnvironmentVariable);
        Assert.True(restoredManifest.Variables[0].ReadOnly);
        Assert.Equal("BaseTimeoutMs * 1000", restoredManifest.Variables[1].InitialExpression);
        Assert.True(restoredManifest.Variables[2].HasExplicitNullDefault);
        Assert.Null(restoredManifest.Variables[2].DefaultValue);
        var regions = Assert.IsAssignableFrom<IList<object?>>(restoredManifest.Variables[3].DefaultValue);
        Assert.Equal(["us-east", "eu-west"], regions.Cast<string>().ToArray());

        // Also test object map short-form deserialization for manifest variables and environment
        const string mapFormManifestJson = """
        {
          "formatVersion": "0.1",
          "id": "com.automaui.shortform",
          "name": "ShortForm",
          "version": "1.0.0",
          "environment": {
            "RETRY_LIMIT": {
              "type": "int",
              "required": false,
              "defaultValue": "5"
            }
          },
          "variables": {
            "NullVar": null,
            "FromEnv": {
              "type": "int",
              "fromEnvironment": "RETRY_LIMIT",
              "readOnly": true
            },
            "ExprVar": {
              "type": "int",
              "expression": "FromEnv + 1"
            }
          }
        }
        """;

        var parsedShortForm = AutomationManifestSerializer.Deserialize(mapFormManifestJson);
        Assert.NotNull(parsedShortForm.Environment);
        Assert.Equal("int", parsedShortForm.Environment[0].Type);
        Assert.NotNull(parsedShortForm.Variables);
        Assert.True(parsedShortForm.Variables[0].HasExplicitNullDefault);
        Assert.Equal("RETRY_LIMIT", parsedShortForm.Variables[1].EnvironmentVariable);
        Assert.True(parsedShortForm.Variables[1].ReadOnly);
        Assert.Equal("FromEnv + 1", parsedShortForm.Variables[2].InitialExpression);

        // Test Graph document variables and GraphVariableReference round-trip
        var graph = new AutomationGraphDocument
        {
            FormatVersion = "0.1",
            Id = "main_graph",
            Name = "Main Graph",
            EntrypointNodeId = "write_node",
            Variables =
            [
                new AutomationVariableDeclaration
                {
                    Name = "WorkflowCounter",
                    Type = "int",
                    Scope = "workflow",
                    DefaultValue = 1
                }
            ],
            Nodes =
            [
                new AutomationGraphNode
                {
                    Id = "write_node",
                    Kind = GraphNodeKinds.VariableWrite,
                    Variable = new GraphVariableReference
                    {
                        VariableName = "WorkflowCounter",
                        Scope = "workflow",
                        Expression = "WorkflowCounter + 10",
                        TypeHint = "int"
                    }
                }
            ]
        };

        string graphJson = AutomationGraphSerializer.Serialize(graph);
        var restoredGraph = AutomationGraphSerializer.Deserialize(graphJson);
        Assert.NotNull(restoredGraph.Variables);
        Assert.Single(restoredGraph.Variables);
        Assert.Equal("WorkflowCounter", restoredGraph.Variables[0].Name);
        Assert.Equal("workflow", restoredGraph.Variables[0].Scope);
        Assert.Equal("workflow", restoredGraph.Nodes[0].Variable!.Scope);
        Assert.Equal("WorkflowCounter + 10", restoredGraph.Nodes[0].Variable!.Expression);
    }
}
