using AutoCore;
using AutoSerialization;
using Xunit;

namespace AutoSerialization.Tests;

public sealed class ScriptValidatorTests
{
    private readonly AutomationScriptValidator _validator = new();

    [Fact]
    public void Validate_ValidMinimalScript_ReturnsSuccess()
    {
        var script = new AutomationScriptDocument
        {
            Id = "valid_minimal",
            FormatVersion = "0.1",
            Nodes = new List<AutomationScriptNode>
            {
                new()
                {
                    Id = "step_1",
                    Kind = ScriptNodeKinds.Action,
                    Service = new ScriptServiceReference("Acme.Pdf", "ExtractText")
                }
            }
        };

        var result = _validator.Validate(script);

        Assert.True(result.IsValid);
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public void Validate_ValidComplexScript_ReturnsSuccess()
    {
        var script = new AutomationScriptDocument
        {
            Id = "complex_workflow",
            FormatVersion = "0.1",
            Variables = new List<AutomationVariableDeclaration>
            {
                new() { Name = "Counter", Type = "int" }
            },
            EntrypointNodeId = "step1",
            Nodes = new List<AutomationScriptNode>
            {
                new()
                {
                    Id = "step1",
                    Kind = ScriptNodeKinds.Action,
                    Order = 1,
                    Next = "cond1",
                    Service = new ScriptServiceReference("Acme.Data", "Fetch"),
                    Outputs = new List<ScriptOutputDeclaration> { new("items", "array") }
                },
                new()
                {
                    Id = "cond1",
                    Kind = ScriptNodeKinds.Condition,
                    Order = 2,
                    DependsOn = new[] { "step1" },
                    ControlFlow = new ScriptControlFlow
                    {
                        Condition = "items.length > 0",
                        ThenNodeId = "loop1",
                        ElseNodeId = "end_step"
                    }
                },
                new()
                {
                    Id = "loop1",
                    Kind = ScriptNodeKinds.Loop,
                    Order = 3,
                    ControlFlow = new ScriptControlFlow
                    {
                        LoopKind = "forEach",
                        Collection = "items",
                        BodyNodeId = "process_item",
                        CompletedNodeId = "end_step"
                    }
                },
                new()
                {
                    Id = "process_item",
                    Kind = ScriptNodeKinds.Action,
                    Service = new ScriptServiceReference("Acme.Process", "Item"),
                    Parameters = new Dictionary<string, ScriptParameterValue>
                    {
                        ["input"] = ScriptParameterValue.FromNodeOutput("step1", "items")
                    }
                },
                new()
                {
                    Id = "end_step",
                    Kind = ScriptNodeKinds.Return,
                    Order = 4
                }
            },
            Transitions = new List<ScriptTransition>
            {
                new("step1", "cond1", "next"),
                new("cond1", "loop1", "then"),
                new("cond1", "end_step", "else")
            }
        };

        var result = _validator.Validate(script);

        Assert.True(result.IsValid);
        Assert.Empty(result.Diagnostics);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_EmptyScriptText_ReportsEmptyScriptDocument(string? json)
    {
        var result = _validator.Validate(json!);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.EmptyScriptDocument);
    }

    [Fact]
    public void Validate_MalformedJson_ReportsInvalidScriptJson()
    {
        string malformed = "{ this is not json }";

        var result = _validator.Validate(malformed);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.InvalidScriptJson);
    }

    [Theory]
    [InlineData("[1, 2, 3]")]
    [InlineData("\"string root\"")]
    [InlineData("123")]
    public void Validate_NonObjectRoot_ReportsInvalidScriptDocumentShape(string json)
    {
        var result = _validator.Validate(json);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.InvalidScriptDocumentShape);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_MissingFormatVersion_ReportsMissingScriptFormatVersion(string? ver)
    {
        var script = new AutomationScriptDocument
        {
            Id = "test_script",
            FormatVersion = ver!,
            Nodes = new List<AutomationScriptNode>
            {
                new() { Id = "s1", Kind = ScriptNodeKinds.Action, Service = new ScriptServiceReference("A", "B") }
            }
        };

        var result = _validator.Validate(script);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.MissingScriptFormatVersion);
    }

    [Theory]
    [InlineData("0.2")]
    [InlineData("1.0")]
    [InlineData("2.5")]
    public void Validate_UnsupportedFormatVersion_ReportsUnsupportedScriptFormatVersion(string ver)
    {
        var script = new AutomationScriptDocument
        {
            Id = "test_script",
            FormatVersion = ver,
            Nodes = new List<AutomationScriptNode>
            {
                new() { Id = "s1", Kind = ScriptNodeKinds.Action, Service = new ScriptServiceReference("A", "B") }
            }
        };

        var result = _validator.Validate(script);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.UnsupportedScriptFormatVersion);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("0.1.0")]
    [InlineData("-1.0")]
    [InlineData("01.0")]
    public void Validate_InvalidFormatVersion_ReportsInvalidScriptFormatVersion(string ver)
    {
        var script = new AutomationScriptDocument
        {
            Id = "test_script",
            FormatVersion = ver,
            Nodes = new List<AutomationScriptNode>
            {
                new() { Id = "s1", Kind = ScriptNodeKinds.Action, Service = new ScriptServiceReference("A", "B") }
            }
        };

        var result = _validator.Validate(script);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.InvalidScriptFormatVersion);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_MissingScriptIdentity_ReportsMissingScriptIdentity(string? id)
    {
        var script = new AutomationScriptDocument
        {
            Id = id!,
            FormatVersion = "0.1",
            Nodes = new List<AutomationScriptNode>
            {
                new() { Id = "s1", Kind = ScriptNodeKinds.Action, Service = new ScriptServiceReference("A", "B") }
            }
        };

        var result = _validator.Validate(script);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.MissingScriptIdentity);
    }

    [Theory]
    [InlineData("invalid name with spaces")]
    [InlineData("script@special!")]
    [InlineData("#id")]
    public void Validate_InvalidScriptIdentity_ReportsInvalidScriptIdentity(string id)
    {
        var script = new AutomationScriptDocument
        {
            Id = id,
            FormatVersion = "0.1",
            Nodes = new List<AutomationScriptNode>
            {
                new() { Id = "s1", Kind = ScriptNodeKinds.Action, Service = new ScriptServiceReference("A", "B") }
            }
        };

        var result = _validator.Validate(script);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.InvalidScriptIdentity);
    }

    [Fact]
    public void Validate_EmptyNodesCollection_ReportsMissingScriptNodes()
    {
        var script = new AutomationScriptDocument
        {
            Id = "empty_nodes",
            FormatVersion = "0.1",
            Nodes = new List<AutomationScriptNode>()
        };

        var result = _validator.Validate(script);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.MissingScriptNodes);
    }

    [Fact]
    public void Validate_NodeMissingId_ReportsMissingNodeIdentity()
    {
        var script = new AutomationScriptDocument
        {
            Id = "node_no_id",
            FormatVersion = "0.1",
            Nodes = new List<AutomationScriptNode>
            {
                new() { Id = "", Kind = ScriptNodeKinds.Action, Service = new ScriptServiceReference("A", "B") }
            }
        };

        var result = _validator.Validate(script);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.MissingNodeIdentity);
    }

    [Theory]
    [InlineData("bad id with spaces")]
    [InlineData("step#1")]
    public void Validate_NodeInvalidId_ReportsInvalidNodeIdentity(string badId)
    {
        var script = new AutomationScriptDocument
        {
            Id = "node_bad_id",
            FormatVersion = "0.1",
            Nodes = new List<AutomationScriptNode>
            {
                new() { Id = badId, Kind = ScriptNodeKinds.Action, Service = new ScriptServiceReference("A", "B") }
            }
        };

        var result = _validator.Validate(script);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.InvalidNodeIdentity);
    }

    [Fact]
    public void Validate_DuplicateNodeId_ReportsDuplicateNodeIdentity()
    {
        var script = new AutomationScriptDocument
        {
            Id = "duplicate_test",
            FormatVersion = "0.1",
            Nodes = new List<AutomationScriptNode>
            {
                new() { Id = "step_1", Kind = ScriptNodeKinds.Action, Service = new ScriptServiceReference("A", "B") },
                new() { Id = "step_1", Kind = ScriptNodeKinds.Action, Service = new ScriptServiceReference("C", "D") }
            }
        };

        var result = _validator.Validate(script);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.DuplicateNodeIdentity);
    }

    [Fact]
    public void Validate_DuplicateNodeIdCaseCollision_ReportsDuplicateNodeIdentity()
    {
        var script = new AutomationScriptDocument
        {
            Id = "case_dup_test",
            FormatVersion = "0.1",
            Nodes = new List<AutomationScriptNode>
            {
                new() { Id = "step_one", Kind = ScriptNodeKinds.Action, Service = new ScriptServiceReference("A", "B") },
                new() { Id = "STEP_ONE", Kind = ScriptNodeKinds.Action, Service = new ScriptServiceReference("C", "D") }
            }
        };

        var result = _validator.Validate(script);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.DuplicateNodeIdentity);
    }

    [Fact]
    public void Validate_NodeMissingKind_ReportsMissingNodeKind()
    {
        var script = new AutomationScriptDocument
        {
            Id = "missing_kind",
            FormatVersion = "0.1",
            Nodes = new List<AutomationScriptNode>
            {
                new() { Id = "s1", Kind = "", Service = new ScriptServiceReference("A", "B") }
            }
        };

        var result = _validator.Validate(script);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.MissingNodeKind);
    }

    [Fact]
    public void Validate_NodeInvalidKind_ReportsInvalidNodeKind()
    {
        var script = new AutomationScriptDocument
        {
            Id = "invalid_kind",
            FormatVersion = "0.1",
            Nodes = new List<AutomationScriptNode>
            {
                new() { Id = "s1", Kind = "unsupported_unknown_kind" }
            }
        };

        var result = _validator.Validate(script);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.InvalidNodeKind);
    }

    [Fact]
    public void Validate_ActionNodeMissingService_ReportsInvalidServiceReference()
    {
        var script = new AutomationScriptDocument
        {
            Id = "action_no_service",
            FormatVersion = "0.1",
            Nodes = new List<AutomationScriptNode>
            {
                new() { Id = "s1", Kind = ScriptNodeKinds.Action, Service = null }
            }
        };

        var result = _validator.Validate(script);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.InvalidServiceReference);
    }

    [Theory]
    [InlineData("", "Action1")]
    [InlineData("Service1", "")]
    [InlineData("   ", "   ")]
    public void Validate_ActionNodeEmptyServiceOrActionId_ReportsInvalidServiceReference(string svc, string act)
    {
        var script = new AutomationScriptDocument
        {
            Id = "action_empty_ids",
            FormatVersion = "0.1",
            Nodes = new List<AutomationScriptNode>
            {
                new() { Id = "s1", Kind = ScriptNodeKinds.Action, Service = new ScriptServiceReference(svc, act) }
            }
        };

        var result = _validator.Validate(script);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.InvalidServiceReference);
    }

    [Fact]
    public void Validate_ActionNodeNonExistentServiceCallback_ReportsInvalidServiceReference()
    {
        var script = new AutomationScriptDocument
        {
            Id = "non_existent_service",
            FormatVersion = "0.1",
            Nodes = new List<AutomationScriptNode>
            {
                new() { Id = "s1", Kind = ScriptNodeKinds.Action, Service = new ScriptServiceReference("UnknownService", "Do") }
            }
        };

        var options = new ScriptValidationOptions
        {
            ServiceExists = id => id == "KnownService"
        };

        var result = _validator.Validate(script, options);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.InvalidServiceReference);
    }

    [Fact]
    public void Validate_ConditionNodeMissingCondition_ReportsInconsistentControlFlow()
    {
        var script = new AutomationScriptDocument
        {
            Id = "cond_no_expr",
            FormatVersion = "0.1",
            Nodes = new List<AutomationScriptNode>
            {
                new()
                {
                    Id = "c1",
                    Kind = ScriptNodeKinds.Condition,
                    ControlFlow = new ScriptControlFlow
                    {
                        ThenNodeId = "end"
                    }
                },
                new() { Id = "end", Kind = ScriptNodeKinds.Return }
            }
        };

        var result = _validator.Validate(script);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.InconsistentControlFlow);
    }

    [Fact]
    public void Validate_ConditionNodeNoTargets_ReportsInconsistentControlFlow()
    {
        var script = new AutomationScriptDocument
        {
            Id = "cond_no_targets",
            FormatVersion = "0.1",
            Nodes = new List<AutomationScriptNode>
            {
                new()
                {
                    Id = "c1",
                    Kind = ScriptNodeKinds.Condition,
                    ControlFlow = new ScriptControlFlow
                    {
                        Condition = "x > 0"
                    }
                }
            }
        };

        var result = _validator.Validate(script);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.InconsistentControlFlow);
    }

    [Fact]
    public void Validate_LoopNodeMissingBodyNodeId_ReportsInconsistentControlFlow()
    {
        var script = new AutomationScriptDocument
        {
            Id = "loop_no_body",
            FormatVersion = "0.1",
            Nodes = new List<AutomationScriptNode>
            {
                new()
                {
                    Id = "loop1",
                    Kind = ScriptNodeKinds.Loop,
                    ControlFlow = new ScriptControlFlow
                    {
                        LoopKind = "forEach",
                        Collection = "items"
                    }
                }
            }
        };

        var result = _validator.Validate(script);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.InconsistentControlFlow);
    }

    [Fact]
    public void Validate_LoopNodeInvalidLoopKind_ReportsInconsistentControlFlow()
    {
        var script = new AutomationScriptDocument
        {
            Id = "loop_bad_kind",
            FormatVersion = "0.1",
            Nodes = new List<AutomationScriptNode>
            {
                new()
                {
                    Id = "loop1",
                    Kind = ScriptNodeKinds.Loop,
                    ControlFlow = new ScriptControlFlow
                    {
                        LoopKind = "infinite_loop_invalid",
                        BodyNodeId = "step1"
                    }
                },
                new() { Id = "step1", Kind = ScriptNodeKinds.Return }
            }
        };

        var result = _validator.Validate(script);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.InconsistentControlFlow);
    }

    [Fact]
    public void Validate_InvalidEntrypointNodeId_ReportsInvalidScriptEntrypoint()
    {
        var script = new AutomationScriptDocument
        {
            Id = "bad_entrypoint",
            FormatVersion = "0.1",
            EntrypointNodeId = "non_existent_start",
            Nodes = new List<AutomationScriptNode>
            {
                new() { Id = "step1", Kind = ScriptNodeKinds.Return }
            }
        };

        var result = _validator.Validate(script);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.InvalidScriptEntrypoint);
    }

    [Fact]
    public void Validate_RequireEntrypointNodeEnabled_ReportsWhenOmitted()
    {
        var script = new AutomationScriptDocument
        {
            Id = "missing_entrypoint",
            FormatVersion = "0.1",
            Nodes = new List<AutomationScriptNode>
            {
                new() { Id = "step1", Kind = ScriptNodeKinds.Return }
            }
        };

        var options = new ScriptValidationOptions { RequireEntrypointNode = true };
        var result = _validator.Validate(script, options);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.InvalidScriptEntrypoint);
    }

    [Fact]
    public void Validate_NextReferenceNotFound_ReportsNodeReferenceNotFound()
    {
        var script = new AutomationScriptDocument
        {
            Id = "missing_next",
            FormatVersion = "0.1",
            Nodes = new List<AutomationScriptNode>
            {
                new()
                {
                    Id = "step1",
                    Kind = ScriptNodeKinds.Action,
                    Service = new ScriptServiceReference("A", "B"),
                    Next = "ghost_node"
                }
            }
        };

        var result = _validator.Validate(script);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.NodeReferenceNotFound);
    }

    [Fact]
    public void Validate_DependsOnNotFound_ReportsNodeReferenceNotFound()
    {
        var script = new AutomationScriptDocument
        {
            Id = "missing_dep",
            FormatVersion = "0.1",
            Nodes = new List<AutomationScriptNode>
            {
                new()
                {
                    Id = "step1",
                    Kind = ScriptNodeKinds.Action,
                    Service = new ScriptServiceReference("A", "B"),
                    DependsOn = new[] { "ghost_dependency" }
                }
            }
        };

        var result = _validator.Validate(script);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.NodeReferenceNotFound);
    }

    [Fact]
    public void Validate_ConditionTargetNotFound_ReportsNodeReferenceNotFound()
    {
        var script = new AutomationScriptDocument
        {
            Id = "cond_target_missing",
            FormatVersion = "0.1",
            Nodes = new List<AutomationScriptNode>
            {
                new()
                {
                    Id = "c1",
                    Kind = ScriptNodeKinds.Condition,
                    ControlFlow = new ScriptControlFlow
                    {
                        Condition = "x > 1",
                        ThenNodeId = "ghost_then"
                    }
                }
            }
        };

        var result = _validator.Validate(script);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.NodeReferenceNotFound);
    }

    [Fact]
    public void Validate_LoopTargetNotFound_ReportsNodeReferenceNotFound()
    {
        var script = new AutomationScriptDocument
        {
            Id = "loop_target_missing",
            FormatVersion = "0.1",
            Nodes = new List<AutomationScriptNode>
            {
                new()
                {
                    Id = "l1",
                    Kind = ScriptNodeKinds.Loop,
                    ControlFlow = new ScriptControlFlow
                    {
                        LoopKind = "forEach",
                        BodyNodeId = "ghost_body"
                    }
                }
            }
        };

        var result = _validator.Validate(script);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.NodeReferenceNotFound);
    }

    [Fact]
    public void Validate_ParameterNodeOutputNotFound_ReportsNodeReferenceNotFound()
    {
        var script = new AutomationScriptDocument
        {
            Id = "param_ref_missing",
            FormatVersion = "0.1",
            Nodes = new List<AutomationScriptNode>
            {
                new()
                {
                    Id = "step1",
                    Kind = ScriptNodeKinds.Action,
                    Service = new ScriptServiceReference("A", "B"),
                    Parameters = new Dictionary<string, ScriptParameterValue>
                    {
                        ["input"] = ScriptParameterValue.FromNodeOutput("non_existent_node", "out")
                    }
                }
            }
        };

        var result = _validator.Validate(script);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.NodeReferenceNotFound);
    }

    [Fact]
    public void Validate_TransitionTargetNotFound_ReportsNodeReferenceNotFound()
    {
        var script = new AutomationScriptDocument
        {
            Id = "trans_ref_missing",
            FormatVersion = "0.1",
            Nodes = new List<AutomationScriptNode>
            {
                new() { Id = "step1", Kind = ScriptNodeKinds.Return }
            },
            Transitions = new List<ScriptTransition>
            {
                new("step1", "non_existent_target")
            }
        };

        var result = _validator.Validate(script);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.NodeReferenceNotFound);
    }

    [Fact]
    public void Validate_SelfReferencingDependsOn_ReportsSelfReferencingNode()
    {
        var script = new AutomationScriptDocument
        {
            Id = "self_dep",
            FormatVersion = "0.1",
            Nodes = new List<AutomationScriptNode>
            {
                new()
                {
                    Id = "step1",
                    Kind = ScriptNodeKinds.Action,
                    Service = new ScriptServiceReference("A", "B"),
                    DependsOn = new[] { "step1" }
                }
            }
        };

        var result = _validator.Validate(script);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.SelfReferencingNode);
    }

    [Fact]
    public void Validate_SelfReferencingNext_ReportsSelfReferencingNode()
    {
        var script = new AutomationScriptDocument
        {
            Id = "self_next",
            FormatVersion = "0.1",
            Nodes = new List<AutomationScriptNode>
            {
                new()
                {
                    Id = "step1",
                    Kind = ScriptNodeKinds.Action,
                    Service = new ScriptServiceReference("A", "B"),
                    Next = "step1"
                }
            }
        };

        var result = _validator.Validate(script);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.SelfReferencingNode);
    }

    [Fact]
    public void Validate_SelfReferencingParameter_ReportsSelfReferencingNode()
    {
        var script = new AutomationScriptDocument
        {
            Id = "self_param",
            FormatVersion = "0.1",
            Nodes = new List<AutomationScriptNode>
            {
                new()
                {
                    Id = "step1",
                    Kind = ScriptNodeKinds.Action,
                    Service = new ScriptServiceReference("A", "B"),
                    Parameters = new Dictionary<string, ScriptParameterValue>
                    {
                        ["x"] = ScriptParameterValue.FromNodeOutput("step1", "x")
                    }
                }
            }
        };

        var result = _validator.Validate(script);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.SelfReferencingNode);
    }

    [Fact]
    public void Validate_CircularDependency_Direct_ReportsCircularDependencyDetected()
    {
        // A depends on B, B depends on A
        var script = new AutomationScriptDocument
        {
            Id = "cycle_direct",
            FormatVersion = "0.1",
            Nodes = new List<AutomationScriptNode>
            {
                new()
                {
                    Id = "nodeA",
                    Kind = ScriptNodeKinds.Action,
                    Service = new ScriptServiceReference("A", "B"),
                    DependsOn = new[] { "nodeB" }
                },
                new()
                {
                    Id = "nodeB",
                    Kind = ScriptNodeKinds.Action,
                    Service = new ScriptServiceReference("A", "B"),
                    DependsOn = new[] { "nodeA" }
                }
            }
        };

        var result = _validator.Validate(script);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.CircularDependencyDetected);
    }

    [Fact]
    public void Validate_CircularDependency_Indirect_ReportsCircularDependencyDetected()
    {
        // A -> B -> C -> A
        var script = new AutomationScriptDocument
        {
            Id = "cycle_indirect",
            FormatVersion = "0.1",
            Nodes = new List<AutomationScriptNode>
            {
                new() { Id = "A", Kind = ScriptNodeKinds.Action, Service = new ScriptServiceReference("A", "1"), DependsOn = new[] { "B" } },
                new() { Id = "B", Kind = ScriptNodeKinds.Action, Service = new ScriptServiceReference("A", "2"), DependsOn = new[] { "C" } },
                new() { Id = "C", Kind = ScriptNodeKinds.Action, Service = new ScriptServiceReference("A", "3"), DependsOn = new[] { "A" } }
            }
        };

        var result = _validator.Validate(script);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.CircularDependencyDetected);
    }

    [Fact]
    public void Validate_CircularNextChain_ReportsCircularDependencyDetected()
    {
        // A.next = B, B.next = A
        var script = new AutomationScriptDocument
        {
            Id = "cycle_next",
            FormatVersion = "0.1",
            Nodes = new List<AutomationScriptNode>
            {
                new() { Id = "nodeA", Kind = ScriptNodeKinds.Action, Service = new ScriptServiceReference("A", "B"), Next = "nodeB" },
                new() { Id = "nodeB", Kind = ScriptNodeKinds.Action, Service = new ScriptServiceReference("A", "B"), Next = "nodeA" }
            }
        };

        var result = _validator.Validate(script);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.CircularDependencyDetected);
    }

    [Fact]
    public void Validate_InvalidExecutionOrder_OrderContradictsDependency_ReportsInvalidExecutionOrder()
    {
        // Node2 (Order = 1) depends on Node1 (Order = 2)
        var script = new AutomationScriptDocument
        {
            Id = "conflicting_order",
            FormatVersion = "0.1",
            Nodes = new List<AutomationScriptNode>
            {
                new()
                {
                    Id = "step1",
                    Kind = ScriptNodeKinds.Action,
                    Service = new ScriptServiceReference("A", "B"),
                    Order = 2
                },
                new()
                {
                    Id = "step2",
                    Kind = ScriptNodeKinds.Action,
                    Service = new ScriptServiceReference("A", "B"),
                    Order = 1,
                    DependsOn = new[] { "step1" }
                }
            }
        };

        var result = _validator.Validate(script);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.InvalidExecutionOrder);
    }

    [Fact]
    public void Validate_InvalidScriptVariable_ReportsInvalidScriptVariable()
    {
        var script = new AutomationScriptDocument
        {
            Id = "bad_var",
            FormatVersion = "0.1",
            Variables = new List<AutomationVariableDeclaration>
            {
                new() { Name = "invalid var with spaces", Type = "int" }
            },
            Nodes = new List<AutomationScriptNode>
            {
                new() { Id = "s1", Kind = ScriptNodeKinds.Return }
            }
        };

        var result = _validator.Validate(script);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.InvalidScriptVariable);
    }

    [Fact]
    public void Validate_DuplicateScriptVariable_ReportsDuplicateScriptVariable()
    {
        var script = new AutomationScriptDocument
        {
            Id = "dup_var",
            FormatVersion = "0.1",
            Variables = new List<AutomationVariableDeclaration>
            {
                new() { Name = "Count", Type = "int" },
                new() { Name = "count", Type = "int" }
            },
            Nodes = new List<AutomationScriptNode>
            {
                new() { Id = "s1", Kind = ScriptNodeKinds.Return }
            }
        };

        var result = _validator.Validate(script);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == ScriptDiagnosticCodes.DuplicateScriptVariable);
    }
}

