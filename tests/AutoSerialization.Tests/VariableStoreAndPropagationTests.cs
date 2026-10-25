using AutoCore;
using Xunit;

namespace AutoSerialization.Tests;

public class VariableStoreAndPropagationTests
{
    [Fact]
    public void StoreScopesAndLifetimes_PrecedenceShadowingAndLifecycleExit_EnforcesVisibilityAndVAR010_VAR011()
    {
        var provider = new DictionaryEnvironmentVariableProvider(
        [
            new KeyValuePair<string, string?>("SHARED_KEY", "from_environment")
        ]);

        var store = new AutomationVariableStore();
        store.InitializeEnvironment(
        [
            new AutomationEnvironmentVariableDeclaration { Name = "SHARED_KEY", Type = "string", Required = true }
        ], provider);

        store.InitializeVariables(
        [
            new AutomationVariableDeclaration { Name = "SHARED_KEY", Type = "string", DefaultValue = "from_package" },
            new AutomationVariableDeclaration { Name = "PkgCounter", Type = "int", DefaultValue = 1 }
        ], VariableScope.Package, provider);

        // Package shadows Environment
        Assert.Equal("from_package", store.Get<string>("SHARED_KEY"));
        Assert.True(store.TryGetValue("SHARED_KEY", out var envExplicit, out _, explicitScope: VariableScope.Environment));
        Assert.Equal("from_environment", envExplicit);

        // Enter Workflow scope
        using (store.BeginWorkflowScope(
        [
            new AutomationVariableDeclaration { Name = "SHARED_KEY", Type = "string", DefaultValue = "from_workflow" },
            new AutomationVariableDeclaration { Name = "WorkflowTemp", Type = "string", DefaultValue = "wf_only" }
        ], out var wfDiags, provider))
        {
            Assert.True(wfDiags.IsValid);
            Assert.True(store.HasActiveWorkflowScope);

            // Workflow shadows Package
            Assert.Equal("from_workflow", store.Get<string>("SHARED_KEY"));
            Assert.Equal("wf_only", store.Get<string>("WorkflowTemp"));

            // Enter Local scope
            using (store.BeginLocalScope(
            [
                new AutomationVariableDeclaration { Name = "SHARED_KEY", Type = "string", DefaultValue = "from_local" },
                new AutomationVariableDeclaration { Name = "BlockSecret", Type = "int", DefaultValue = 99 }
            ], out var localDiags, provider))
            {
                Assert.True(localDiags.IsValid);
                Assert.Equal(1, store.ActiveLocalScopeDepth);

                // Local shadows Workflow, Package, and Environment
                Assert.Equal("from_local", store.Get<string>("SHARED_KEY"));
                Assert.Equal(99, store.Get<int>("BlockSecret"));

                // Explicit scope resolution reaches outer scopes directly
                Assert.True(store.TryGetValue("SHARED_KEY", out var wfVal, out _, explicitScope: VariableScope.Workflow));
                Assert.Equal("from_workflow", wfVal);
                Assert.True(store.TryGetValue("SHARED_KEY", out var pkgVal, out _, explicitScope: VariableScope.Package));
                Assert.Equal("from_package", pkgVal);
            }

            // Local scope has exited -> BlockSecret is now out-of-scope (VAR011), while SHARED_KEY resolves to Workflow again
            Assert.Equal(0, store.ActiveLocalScopeDepth);
            Assert.Equal("from_workflow", store.Get<string>("SHARED_KEY"));
            Assert.False(store.TryGetValue("BlockSecret", out _, out var blockExitDiag));
            Assert.NotNull(blockExitDiag);
            Assert.Equal(VariableDiagnosticCodes.InaccessibleVariableScope, blockExitDiag!.Code);
        }

        // Workflow scope has exited -> WorkflowTemp is now out-of-scope (VAR011), while SHARED_KEY resolves to Package
        Assert.False(store.HasActiveWorkflowScope);
        Assert.Equal("from_package", store.Get<string>("SHARED_KEY"));
        Assert.False(store.TryGetValue("WorkflowTemp", out _, out var wfExitDiag));
        Assert.NotNull(wfExitDiag);
        Assert.Equal(VariableDiagnosticCodes.InaccessibleVariableScope, wfExitDiag!.Code);

        // Requesting explicit Workflow or Local scope when inactive -> VAR011
        Assert.False(store.TryGetValue("SHARED_KEY", out _, out var inactiveWfDiag, explicitScope: VariableScope.Workflow));
        Assert.Equal(VariableDiagnosticCodes.InaccessibleVariableScope, inactiveWfDiag!.Code);
        Assert.False(store.TryGetValue("SHARED_KEY", out _, out var inactiveLocalDiag, explicitScope: VariableScope.Local));
        Assert.Equal(VariableDiagnosticCodes.InaccessibleVariableScope, inactiveLocalDiag!.Code);

        // Never-declared variable -> VAR010
        Assert.False(store.TryGetValue("NeverDeclaredVar", out _, out var unresolvedDiag));
        Assert.NotNull(unresolvedDiag);
        Assert.Equal(VariableDiagnosticCodes.UnresolvedVariableReference, unresolvedDiag!.Code);
    }

    [Fact]
    public void LoopIterationScope_AdvancesAndEnforcesReadOnlyAndBlockExit()
    {
        var store = new AutomationVariableStore();
        store.InitializeVariables(
        [
            new AutomationVariableDeclaration { Name = "Accumulator", Type = "int", DefaultValue = 0 }
        ]);

        using (var loopScope = store.BeginLoopIterationScope(
            "currentItem",
            AutomationTypeDescriptor.String,
            "first",
            out var loopDiags,
            "currentIndex",
            0))
        {
            Assert.True(loopDiags.IsValid);
            Assert.Equal("first", store.Get<string>("currentItem"));
            Assert.Equal(0, store.Get<int>("currentIndex"));

            // Loop iteration variables are read-only against user assignment (VAR012)
            Assert.False(store.TryAssign("currentItem", "overwrite", out var roDiag));
            Assert.NotNull(roDiag);
            Assert.Equal(VariableDiagnosticCodes.ReadOnlyVariableAssignment, roDiag!.Code);

            // Advancing iteration updates values deterministically
            Assert.True(loopScope.TryAdvanceIteration("second", 1, out var advDiag));
            Assert.Null(advDiag);
            Assert.Equal("second", store.Get<string>("currentItem"));
            Assert.Equal(1, store.Get<int>("currentIndex"));

            // Advancing with incompatible type fails with VAR013
            Assert.False(loopScope.TryAdvanceIteration(12345, 2, out var badAdvDiag));
            Assert.NotNull(badAdvDiag);
            Assert.Equal(VariableDiagnosticCodes.IncompatibleVariableAssignment, badAdvDiag!.Code);
        }

        // After loop scope disposal, currentItem and currentIndex are out of scope (VAR011)
        Assert.False(store.TryGetValue("currentItem", out _, out var exitedItemDiag));
        Assert.Equal(VariableDiagnosticCodes.InaccessibleVariableScope, exitedItemDiag!.Code);
        Assert.False(store.TryGetValue("currentIndex", out _, out var exitedIndexDiag));
        Assert.Equal(VariableDiagnosticCodes.InaccessibleVariableScope, exitedIndexDiag!.Code);
    }

    [Fact]
    public void AssignmentAndMutability_ValidCoercionsReadOnlyAndIncompatibleTypes_EnforcesVAR012AndVAR013()
    {
        var store = new AutomationVariableStore();
        store.InitializeEnvironment(
        [
            new AutomationEnvironmentVariableDeclaration { Name = "ENV_CONFIG", Type = "string", DefaultValue = "prod" }
        ]);

        var initResult = store.InitializeVariables(
        [
            new AutomationVariableDeclaration { Name = "ReadOnlyConst", Type = "string", DefaultValue = "v1", ReadOnly = true },
            new AutomationVariableDeclaration { Name = "Counter", Type = "int", DefaultValue = 1 },
            new AutomationVariableDeclaration { Name = "TotalLong", Type = "long", DefaultValue = 100L },
            new AutomationVariableDeclaration { Name = "Ratio", Type = "double", DefaultValue = 1.5 },
            new AutomationVariableDeclaration { Name = "NullableTitle", Type = "string?", DefaultValue = "initial" },
            new AutomationVariableDeclaration { Name = "Items", Type = "string[]", DefaultValue = new List<object?> { "a" } }
        ]);
        Assert.True(initResult.IsValid);

        // Valid assignments & widening coercions (int -> long, int -> double)
        store.Set("Counter", 42);
        Assert.Equal(42, store.Get<int>("Counter"));

        Assert.True(store.TryAssign("TotalLong", 250, out _, AutomationTypeDescriptor.Integer));
        Assert.Equal(250L, store.Get<long>("TotalLong"));

        Assert.True(store.TryAssign("Ratio", 10, out _, AutomationTypeDescriptor.Integer));
        Assert.Equal(10.0, store.Get<double>("Ratio"));

        Assert.True(store.TryAssign("NullableTitle", null, out _));
        Assert.Null(store.Get<string?>("NullableTitle"));

        Assert.True(store.TryAssign("Items", new[] { "x", "y" }, out _));
        Assert.Equal(2, ((IList<object?>)store.GetAll()["Items"]!).Count);

        // Assigning to read-only variable -> VAR012
        Assert.False(store.TryAssign("ReadOnlyConst", "v2", out var roDiag));
        Assert.NotNull(roDiag);
        Assert.Equal(VariableDiagnosticCodes.ReadOnlyVariableAssignment, roDiag!.Code);
        Assert.Throws<InvalidOperationException>(() => store.Set("ReadOnlyConst", "v2"));

        // Assigning to environment variable -> VAR012
        Assert.False(store.TryAssign("ENV_CONFIG", "staging", out var envDiag));
        Assert.NotNull(envDiag);
        Assert.Equal(VariableDiagnosticCodes.ReadOnlyVariableAssignment, envDiag!.Code);

        // Assigning incompatible value or null to non-nullable -> VAR013
        Assert.False(store.TryAssign("Counter", "not_a_number", out var typeDiag));
        Assert.NotNull(typeDiag);
        Assert.Equal(VariableDiagnosticCodes.IncompatibleVariableAssignment, typeDiag!.Code);

        Assert.False(store.TryAssign("Counter", null, out var nullDiag));
        Assert.NotNull(nullDiag);
        Assert.Equal(VariableDiagnosticCodes.IncompatibleVariableAssignment, nullDiag!.Code);
    }

    [Fact]
    public void Propagation_ExpressionsNodeOutputsScriptParametersAndGraphVariableNodes_PropagatesDeterministically()
    {
        var store = new AutomationVariableStore();
        var initResult = store.InitializeVariables(
        [
            new AutomationVariableDeclaration { Name = "BasePrice", Type = "double", DefaultValue = 100.0 },
            new AutomationVariableDeclaration { Name = "TaxRate", Type = "double", DefaultValue = 0.15 },
            new AutomationVariableDeclaration { Name = "FinalPrice", Type = "double", DefaultValue = 0.0 },
            new AutomationVariableDeclaration { Name = "StatusMessage", Type = "string", DefaultValue = "" },
            new AutomationVariableDeclaration { Name = "BatchId", Type = "string", DefaultValue = "" },
            new AutomationVariableDeclaration { Name = "OrderCount", Type = "int", DefaultValue = 0 }
        ]);
        Assert.True(initResult.IsValid);

        // 1. Propagate expression to variable
        Assert.True(store.PropagateExpressionToVariable(
            "FinalPrice",
            "BasePrice + (BasePrice * TaxRate)",
            out var calcPrice,
            out var exprDiags));
        Assert.True(exprDiags.IsValid);
        Assert.Equal(115.0, (double)calcPrice!, 3);
        Assert.Equal(115.0, store.Get<double>("FinalPrice"), 3);

        // Incompatible expression propagation -> VAR013
        Assert.False(store.PropagateExpressionToVariable(
            "OrderCount",
            "\"string_cannot_assign_to_int\"",
            out _,
            out var badExprDiags));
        Assert.False(badExprDiags.IsValid);
        Assert.Contains(badExprDiags.Diagnostics, d => d.Code == VariableDiagnosticCodes.IncompatibleVariableAssignment);

        // 2. Propagate script node outputs into store and bound variables
        var scriptOutputs = new List<ScriptOutputDeclaration>
        {
            new("batchId", "string", "BatchId", "Generated batch ID"),
            new("processedCount", "int", "OrderCount", "Number of orders")
        };
        var producedValues = new Dictionary<string, object?>
        {
            ["batchId"] = "BATCH-2026-01",
            ["processedCount"] = 7
        };

        Assert.True(store.PropagateScriptNodeOutputs("start_batch", scriptOutputs, producedValues, out var nodeOutDiags));
        Assert.True(nodeOutDiags.IsValid);
        Assert.Equal("BATCH-2026-01", store.Get<string>("BatchId"));
        Assert.Equal(7, store.Get<int>("OrderCount"));

        // Expression can now reference @start_batch.batchId and node output context
        bool statusOk = store.PropagateExpressionToVariable(
            "StatusMessage",
            "@start_batch.batchId + \":\" + BatchId",
            out var statusVal,
            out var statusDiags);
        Assert.True(statusOk, string.Join("; ", statusDiags.Diagnostics.Select(d => d.ToString())));
        Assert.True(statusDiags.IsValid);
        Assert.Equal("BATCH-2026-01:BATCH-2026-01", statusVal);

        // 3. Resolve ScriptParameterValue (variable, node output, expression, literal)
        Assert.True(store.ResolveScriptParameterValue(
            ScriptParameterValue.FromVariable("OrderCount"),
            out var resolvedVarParam,
            out _,
            AutomationTypeDescriptor.Integer));
        Assert.Equal(7, resolvedVarParam);

        Assert.True(store.ResolveScriptParameterValue(
            ScriptParameterValue.FromNodeOutput("start_batch", "batchId"),
            out var resolvedNodeOutParam,
            out _,
            AutomationTypeDescriptor.String));
        Assert.Equal("BATCH-2026-01", resolvedNodeOutParam);

        Assert.True(store.ResolveScriptParameterValue(
            ScriptParameterValue.FromExpression("OrderCount * 2"),
            out var resolvedExprParam,
            out _,
            AutomationTypeDescriptor.Integer));
        Assert.Equal(14, resolvedExprParam);

        Assert.True(store.ResolveScriptParameterValue(
            ScriptParameterValue.FromLiteral("explicit-literal"),
            out var resolvedLitParam,
            out _,
            AutomationTypeDescriptor.String));
        Assert.Equal("explicit-literal", resolvedLitParam);

        // 4. Execute Graph variableWrite and variableRead nodes
        var writeNode = new AutomationGraphNode
        {
            Id = "write_order_count",
            Kind = GraphNodeKinds.VariableWrite,
            Variable = new GraphVariableReference
            {
                VariableName = "OrderCount",
                TypeHint = "int",
                Expression = "OrderCount + 3"
            }
        };

        Assert.True(store.ExecuteGraphVariableWrite(
            writeNode,
            incomingEdgeValue: null,
            incomingEdgeType: null,
            out var writtenVal,
            out var writeDiags,
            hasIncomingEdgeValue: false));
        Assert.True(writeDiags.IsValid);
        Assert.Equal(10, writtenVal);

        var readNode = new AutomationGraphNode
        {
            Id = "read_order_count",
            Kind = GraphNodeKinds.VariableRead,
            Variable = new GraphVariableReference
            {
                VariableName = "OrderCount",
                TypeHint = "int"
            }
        };

        Assert.True(store.ExecuteGraphVariableRead(readNode, out var readVal, out var readDiags));
        Assert.True(readDiags.IsValid);
        Assert.Equal(10, readVal);
        Assert.True(store.TryGetNodeOutput("read_order_count", GraphPortNames.Value, out var portVal));
        Assert.Equal(10, portVal);
    }

    [Fact]
    public void CrossDocumentValidation_GraphAndScriptWithManifest_DetectsScopeMutabilityAndTypeViolations()
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "com.automaui.crossdoc",
            Name = "CrossDoc",
            Version = "1.0.0",
            Environment =
            [
                new AutomationEnvironmentVariableDeclaration { Name = "GLOBAL_ENV", Type = "string", Required = true, DefaultValue = "prod" }
            ],
            Variables =
            [
                new AutomationVariableDeclaration { Name = "ImmutablePkgVar", Type = "string", DefaultValue = "fixed", ReadOnly = true },
                new AutomationVariableDeclaration { Name = "Counter", Type = "int", DefaultValue = 0 },
                new AutomationVariableDeclaration { Name = "Names", Type = "string[]", DefaultValue = new List<object?> { "alice", "bob" } }
            ]
        };

        var graph = new AutomationGraphDocument
        {
            FormatVersion = "0.1",
            Id = "test_graph",
            EntrypointNodeId = "loop_node",
            Nodes =
            [
                new AutomationGraphNode
                {
                    Id = "loop_node",
                    Kind = GraphNodeKinds.Loop,
                    ControlFlow = new GraphControlFlow
                    {
                        LoopKind = "forEach",
                        Collection = "Names",
                        ItemVariable = "currentName",
                        IndexVariable = "currentIdx",
                        BodyNodeId = "inside_loop_write",
                        CompletedNodeId = "outside_loop_read"
                    }
                },
                new AutomationGraphNode
                {
                    Id = "inside_loop_write",
                    Kind = GraphNodeKinds.VariableWrite,
                    Variable = new GraphVariableReference
                    {
                        VariableName = "currentName",
                        Value = "illegal_mutation_of_loop_item"
                    }
                },
                new AutomationGraphNode
                {
                    Id = "outside_loop_read",
                    Kind = GraphNodeKinds.VariableRead,
                    Variable = new GraphVariableReference
                    {
                        VariableName = "currentName"
                    }
                },
                new AutomationGraphNode
                {
                    Id = "write_readonly_pkg",
                    Kind = GraphNodeKinds.VariableWrite,
                    Variable = new GraphVariableReference
                    {
                        VariableName = "ImmutablePkgVar",
                        Value = "illegal"
                    }
                },
                new AutomationGraphNode
                {
                    Id = "write_incompatible_type",
                    Kind = GraphNodeKinds.VariableWrite,
                    Variable = new GraphVariableReference
                    {
                        VariableName = "Counter",
                        Value = "not_an_integer"
                    }
                },
                new AutomationGraphNode
                {
                    Id = "read_undeclared",
                    Kind = GraphNodeKinds.VariableRead,
                    Variable = new GraphVariableReference
                    {
                        VariableName = "DoesNotExistAnywhere"
                    }
                }
            ],
            Edges =
            [
                new GraphEdge { SourceNodeId = "loop_node", SourcePort = GraphPortNames.Body, TargetNodeId = "inside_loop_write", TargetPort = GraphPortNames.Input },
                new GraphEdge { SourceNodeId = "loop_node", SourcePort = GraphPortNames.Completed, TargetNodeId = "outside_loop_read", TargetPort = GraphPortNames.Input },
                new GraphEdge { SourceNodeId = "outside_loop_read", SourcePort = GraphPortNames.Output, TargetNodeId = "write_readonly_pkg", TargetPort = GraphPortNames.Value },
                new GraphEdge { SourceNodeId = "write_readonly_pkg", SourcePort = GraphPortNames.Output, TargetNodeId = "write_incompatible_type", TargetPort = GraphPortNames.Value },
                new GraphEdge { SourceNodeId = "write_incompatible_type", SourcePort = GraphPortNames.Output, TargetNodeId = "read_undeclared", TargetPort = GraphPortNames.Input }
            ]
        };

        var graphResult = new AutomationGraphValidator().Validate(
            graph,
            new GraphValidationOptions
            {
                Manifest = manifest
            });

        Assert.False(graphResult.IsValid);
        Assert.Contains(graphResult.Diagnostics, d => d.Code == VariableDiagnosticCodes.ReadOnlyVariableAssignment && d.Path == "inside_loop_write");
        Assert.Contains(graphResult.Diagnostics, d => d.Code == VariableDiagnosticCodes.InaccessibleVariableScope && d.Path == "outside_loop_read");
        Assert.Contains(graphResult.Diagnostics, d => d.Code == VariableDiagnosticCodes.ReadOnlyVariableAssignment && d.Path == "write_readonly_pkg");
        Assert.Contains(graphResult.Diagnostics, d => d.Code == VariableDiagnosticCodes.IncompatibleVariableAssignment && d.Path == "write_incompatible_type");
        Assert.Contains(graphResult.Diagnostics, d => d.Code == VariableDiagnosticCodes.UnresolvedVariableReference && d.Path == "read_undeclared");

        // Now test Script validation with Manifest
        var script = new AutomationScriptDocument
        {
            FormatVersion = "0.1",
            Id = "test_script",
            EntrypointNodeId = "step_loop",
            Nodes =
            [
                new AutomationScriptNode
                {
                    Id = "step_loop",
                    Kind = ScriptNodeKinds.Loop,
                    ControlFlow = new ScriptControlFlow
                    {
                        LoopKind = "forEach",
                        Collection = "Names",
                        ItemVariable = "loopItem",
                        BodyNodeId = "step_body",
                        CompletedNodeId = "step_after"
                    }
                },
                new AutomationScriptNode
                {
                    Id = "step_body",
                    Kind = ScriptNodeKinds.Action,
                    Service = new ScriptServiceReference("Acme.Test", "Run"),
                    Outputs =
                    [
                        new ScriptOutputDeclaration("res", "string", "ImmutablePkgVar")
                    ]
                },
                new AutomationScriptNode
                {
                    Id = "step_after",
                    Kind = ScriptNodeKinds.Action,
                    Service = new ScriptServiceReference("Acme.Test", "RunAfter"),
                    Parameters = new Dictionary<string, ScriptParameterValue>
                    {
                        ["leakedItem"] = ScriptParameterValue.FromVariable("loopItem"),
                        ["missingVar"] = ScriptParameterValue.FromVariable("NonExistentScriptVar")
                    },
                    Outputs =
                    [
                        new ScriptOutputDeclaration("badOut", "string", "Counter")
                    ]
                }
            ]
        };

        var scriptResult = new AutomationScriptValidator().Validate(
            script,
            new ScriptValidationOptions
            {
                Manifest = manifest
            });

        Assert.False(scriptResult.IsValid);
        Assert.Contains(scriptResult.Diagnostics, d => d.Code == VariableDiagnosticCodes.ReadOnlyVariableAssignment && d.Path == "step_body");
        Assert.Contains(scriptResult.Diagnostics, d => d.Code == VariableDiagnosticCodes.InaccessibleVariableScope && d.Path == "step_after");
        Assert.Contains(scriptResult.Diagnostics, d => d.Code == VariableDiagnosticCodes.UnresolvedVariableReference && d.Path == "step_after");
        Assert.Contains(scriptResult.Diagnostics, d => d.Code == VariableDiagnosticCodes.IncompatibleVariableAssignment && d.Path == "step_after");
    }
}
