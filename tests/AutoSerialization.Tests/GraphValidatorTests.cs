using AutoCore;
using AutoSerialization;
using Xunit;

namespace AutoSerialization.Tests;

/// <summary>
/// Tests for AutomationGraphValidator: document-level, node-level, connectivity, and version validation.
/// </summary>
public sealed class GraphValidatorTests
{
    private readonly AutomationGraphValidator _validator = new();

    // -----------------------------------------------------------------
    // Helper: minimal valid graph
    // -----------------------------------------------------------------

    private static AutomationGraphDocument MinimalValidGraph(string id = "test_graph") =>
        new()
        {
            Id = id,
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new() { Id = "n1", Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference("Svc", "Act") }
            }
        };

    // -----------------------------------------------------------------
    // Document-level: valid graph
    // -----------------------------------------------------------------

    [Fact]
    public void Validate_MinimalValidGraph_ReturnsSuccess()
    {
        var result = _validator.Validate(MinimalValidGraph());
        Assert.True(result.IsValid, string.Join("; ", result.Diagnostics.Select(d => d.ToString())));
        Assert.Empty(result.Errors);
    }

    [Fact]
    public void Validate_FullValidGraph_ReturnsSuccess()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "invoice_graph",
            FormatVersion = "0.1",
            EntrypointNodeId = "extract",
            Nodes = new List<AutomationGraphNode>
            {
                new() { Id = "extract", Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference("Acme.Pdf", "Extract") },
                new() { Id = "check", Kind = GraphNodeKinds.Condition,
                    ControlFlow = new GraphControlFlow
                    {
                        Condition = "total < 5000",
                        ThenNodeId = "post",
                        ElseNodeId = "finish"
                    }},
                new() { Id = "post", Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference("Acme.Erp", "Create") },
                new() { Id = "finish", Kind = GraphNodeKinds.Return }
            },
            Edges = new List<GraphEdge>
            {
                new("extract", "check", GraphPortNames.Output, GraphPortNames.Input),
                new("check", "post", GraphPortNames.Then),
                new("check", "finish", GraphPortNames.Else),
                new("post", "finish", GraphPortNames.Next)
            }
        };

        var result = _validator.Validate(doc);
        Assert.True(result.IsValid, string.Join("; ", result.Diagnostics.Select(d => d.ToString())));
    }

    // -----------------------------------------------------------------
    // Document-level: format version
    // -----------------------------------------------------------------

    [Fact]
    public void Validate_MissingFormatVersion_ReturnsError()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "g1",
            FormatVersion = "",
            Nodes = new List<AutomationGraphNode>
            {
                new() { Id = "n1", Kind = GraphNodeKinds.Return }
            }
        };

        var result = _validator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == GraphDiagnosticCodes.MissingGraphFormatVersion);
    }

    [Fact]
    public void Validate_UnsupportedFormatVersion_ReturnsError()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "g1",
            FormatVersion = "99.0",
            Nodes = new List<AutomationGraphNode>
            {
                new() { Id = "n1", Kind = GraphNodeKinds.Return }
            }
        };

        var result = _validator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == GraphDiagnosticCodes.UnsupportedGraphFormatVersion);
    }

    [Fact]
    public void Validate_InvalidFormatVersion_ReturnsError()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "g1",
            FormatVersion = "invalid",
            Nodes = new List<AutomationGraphNode>
            {
                new() { Id = "n1", Kind = GraphNodeKinds.Return }
            }
        };

        var result = _validator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == GraphDiagnosticCodes.InvalidGraphFormatVersion);
    }

    [Fact]
    public void Validate_FormatVersionValidation_CanBeDisabled()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "g1",
            FormatVersion = "",
            Nodes = new List<AutomationGraphNode>
            {
                new() { Id = "n1", Kind = GraphNodeKinds.Return }
            }
        };

        var options = new GraphValidationOptions { ValidateFormatVersion = false };
        var result = _validator.Validate(doc, options);

        Assert.DoesNotContain(result.Diagnostics,
            d => d.Code == GraphDiagnosticCodes.MissingGraphFormatVersion);
    }

    // -----------------------------------------------------------------
    // Document-level: identity
    // -----------------------------------------------------------------

    [Fact]
    public void Validate_MissingGraphId_ReturnsError()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "",
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new() { Id = "n1", Kind = GraphNodeKinds.Return }
            }
        };

        var result = _validator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == GraphDiagnosticCodes.MissingGraphIdentity);
    }

    [Theory]
    [InlineData("invalid id")] // space not allowed
    [InlineData("123start")]   // must start with letter/underscore
    [InlineData("a$b")]        // $ not allowed
    public void Validate_InvalidGraphId_ReturnsError(string id)
    {
        var doc = new AutomationGraphDocument
        {
            Id = id,
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new() { Id = "n1", Kind = GraphNodeKinds.Return }
            }
        };

        var result = _validator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == GraphDiagnosticCodes.InvalidGraphIdentity);
    }

    // -----------------------------------------------------------------
    // Document-level: empty nodes
    // -----------------------------------------------------------------

    [Fact]
    public void Validate_NoNodes_WhenRequired_ReturnsError()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "empty_graph",
            FormatVersion = "0.1",
            Nodes = Array.Empty<AutomationGraphNode>()
        };

        var result = _validator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == GraphDiagnosticCodes.MissingGraphNodes);
    }

    [Fact]
    public void Validate_NoNodes_WhenNotRequired_ReturnsSuccess()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "template_graph",
            FormatVersion = "0.1",
            Nodes = Array.Empty<AutomationGraphNode>()
        };

        var options = new GraphValidationOptions { RequireNodes = false };
        var result = _validator.Validate(doc, options);

        Assert.True(result.IsValid);
    }

    // -----------------------------------------------------------------
    // Node-level: identity
    // -----------------------------------------------------------------

    [Fact]
    public void Validate_NodeMissingId_ReturnsError()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "g1",
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new() { Id = "", Kind = GraphNodeKinds.Return }
            }
        };

        var result = _validator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == GraphDiagnosticCodes.MissingGraphNodeIdentity);
    }

    [Theory]
    [InlineData("invalid id")]
    [InlineData("123node")]
    [InlineData("node@name")]
    public void Validate_NodeInvalidId_ReturnsError(string id)
    {
        var doc = new AutomationGraphDocument
        {
            Id = "g1",
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new() { Id = id, Kind = GraphNodeKinds.Return }
            }
        };

        var result = _validator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == GraphDiagnosticCodes.InvalidGraphNodeIdentity);
    }

    [Fact]
    public void Validate_DuplicateNodeId_ExactMatch_ReturnsError()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "g1",
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new() { Id = "node_a", Kind = GraphNodeKinds.Return },
                new() { Id = "node_a", Kind = GraphNodeKinds.Return }
            }
        };

        var result = _validator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == GraphDiagnosticCodes.DuplicateGraphNodeIdentity);
    }

    [Fact]
    public void Validate_DuplicateNodeId_CaseInsensitive_ReturnsError()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "g1",
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new() { Id = "NodeA", Kind = GraphNodeKinds.Return },
                new() { Id = "nodea", Kind = GraphNodeKinds.Return }
            }
        };

        var result = _validator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == GraphDiagnosticCodes.DuplicateGraphNodeIdentity);
    }

    // -----------------------------------------------------------------
    // Node-level: kinds
    // -----------------------------------------------------------------

    [Fact]
    public void Validate_NodeMissingKind_ReturnsError()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "g1",
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new() { Id = "n1", Kind = "" }
            }
        };

        var result = _validator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == GraphDiagnosticCodes.MissingGraphNodeKind);
    }

    [Fact]
    public void Validate_UnrecognizedNodeKind_DefaultOptions_ReturnsError()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "g1",
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new() { Id = "n1", Kind = "customExtensionKind" }
            }
        };

        var result = _validator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == GraphDiagnosticCodes.InvalidGraphNodeKind);
    }

    [Fact]
    public void Validate_UnrecognizedNodeKind_WithAllowUnknown_ReturnsWarning()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "g1",
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new() { Id = "n1", Kind = "customExtensionKind" }
            }
        };

        var options = new GraphValidationOptions { AllowUnknownNodeKinds = true };
        var result = _validator.Validate(doc, options);

        // Should produce a warning, not an error
        Assert.True(result.IsValid); // no errors
        Assert.Contains(result.Warnings, w => w.Code == GraphDiagnosticCodes.InvalidGraphNodeKind);
    }

    // -----------------------------------------------------------------
    // Node-level: kind-specific required properties
    // -----------------------------------------------------------------

    [Fact]
    public void Validate_ActionNode_MissingServiceReference_ReturnsError()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "g1",
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new() { Id = "n1", Kind = GraphNodeKinds.Action, Service = null }
            }
        };

        var result = _validator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == GraphDiagnosticCodes.InvalidGraphServiceReference);
    }

    [Fact]
    public void Validate_ActionNode_EmptyServiceId_ReturnsError()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "g1",
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new()
                {
                    Id = "n1",
                    Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference("", "Act")
                }
            }
        };

        var result = _validator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == GraphDiagnosticCodes.InvalidGraphServiceReference);
    }

    [Fact]
    public void Validate_ActionNode_EmptyActionId_ReturnsError()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "g1",
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new()
                {
                    Id = "n1",
                    Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference("Svc", "")
                }
            }
        };

        var result = _validator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == GraphDiagnosticCodes.InvalidGraphServiceReference);
    }

    [Fact]
    public void Validate_PropertyNode_MissingPropertyReference_ReturnsError()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "g1",
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new() { Id = "n1", Kind = GraphNodeKinds.Property, Property = null }
            }
        };

        var result = _validator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == GraphDiagnosticCodes.MissingRequiredGraphNodeProperty);
    }

    [Theory]
    [InlineData(GraphNodeKinds.VariableRead)]
    [InlineData(GraphNodeKinds.VariableWrite)]
    public void Validate_VariableNode_MissingVariableReference_ReturnsError(string kind)
    {
        var doc = new AutomationGraphDocument
        {
            Id = "g1",
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new() { Id = "n1", Kind = kind, Variable = null }
            }
        };

        var result = _validator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == GraphDiagnosticCodes.MissingRequiredGraphNodeProperty);
    }

    [Fact]
    public void Validate_ConditionNode_MissingCondition_ReturnsError()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "g1",
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new()
                {
                    Id = "n1",
                    Kind = GraphNodeKinds.Condition,
                    ControlFlow = new GraphControlFlow
                    {
                        ThenNodeId = "n2", ElseNodeId = "n3"
                    }
                },
                new() { Id = "n2", Kind = GraphNodeKinds.Return },
                new() { Id = "n3", Kind = GraphNodeKinds.Return }
            }
        };

        var result = _validator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == GraphDiagnosticCodes.InconsistentGraphControlFlow);
    }

    [Fact]
    public void Validate_ConditionNode_MissingBranchTargets_ReturnsError()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "g1",
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new()
                {
                    Id = "n1",
                    Kind = GraphNodeKinds.Condition,
                    ControlFlow = new GraphControlFlow { Condition = "x > 0" }
                }
            }
        };

        var result = _validator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == GraphDiagnosticCodes.InconsistentGraphControlFlow);
    }

    [Fact]
    public void Validate_LoopNode_MissingBodyNodeId_ReturnsError()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "g1",
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new()
                {
                    Id = "n1",
                    Kind = GraphNodeKinds.Loop,
                    ControlFlow = new GraphControlFlow { LoopKind = "forEach" }
                }
            }
        };

        var result = _validator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == GraphDiagnosticCodes.InconsistentGraphControlFlow);
    }

    [Fact]
    public void Validate_LoopNode_InvalidLoopKind_ReturnsError()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "g1",
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new()
                {
                    Id = "n1",
                    Kind = GraphNodeKinds.Loop,
                    ControlFlow = new GraphControlFlow
                    {
                        LoopKind = "invalidKind",
                        BodyNodeId = "body"
                    }
                },
                new() { Id = "body", Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference("Svc", "Act") }
            }
        };

        var result = _validator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == GraphDiagnosticCodes.InconsistentGraphControlFlow);
    }

    // -----------------------------------------------------------------
    // Entrypoint
    // -----------------------------------------------------------------

    [Fact]
    public void Validate_ValidEntrypoint_ReturnsSuccess()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "g1",
            FormatVersion = "0.1",
            EntrypointNodeId = "start",
            Nodes = new List<AutomationGraphNode>
            {
                new() { Id = "start", Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference("Svc", "Act") }
            }
        };

        var result = _validator.Validate(doc);

        Assert.True(result.IsValid, string.Join("; ", result.Diagnostics));
    }

    [Fact]
    public void Validate_EntrypointReferencesNonExistentNode_ReturnsError()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "g1",
            FormatVersion = "0.1",
            EntrypointNodeId = "ghost_node",
            Nodes = new List<AutomationGraphNode>
            {
                new() { Id = "n1", Kind = GraphNodeKinds.Return }
            }
        };

        var result = _validator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == GraphDiagnosticCodes.InvalidGraphEntrypoint);
    }

    // -----------------------------------------------------------------
    // Control-flow references
    // -----------------------------------------------------------------

    [Fact]
    public void Validate_ControlFlow_ThenNodeId_NotFound_ReturnsError()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "g1",
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new()
                {
                    Id = "n1",
                    Kind = GraphNodeKinds.Condition,
                    ControlFlow = new GraphControlFlow
                    {
                        Condition = "x > 0",
                        ThenNodeId = "ghost_node"
                    }
                }
            }
        };

        var result = _validator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == GraphDiagnosticCodes.GraphNodeReferenceNotFound);
    }

    [Fact]
    public void Validate_ControlFlow_SelfReference_ThenNodeId_ReturnsError()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "g1",
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new()
                {
                    Id = "n1",
                    Kind = GraphNodeKinds.Condition,
                    ControlFlow = new GraphControlFlow
                    {
                        Condition = "x > 0",
                        ThenNodeId = "n1" // self-reference
                    }
                }
            }
        };

        var result = _validator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == GraphDiagnosticCodes.SelfReferencingGraphNode);
    }

    [Fact]
    public void Validate_Loop_BodyNodeId_NotFound_ReturnsError()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "g1",
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new()
                {
                    Id = "loop_node",
                    Kind = GraphNodeKinds.Loop,
                    ControlFlow = new GraphControlFlow
                    {
                        LoopKind = "forEach",
                        BodyNodeId = "missing_body"
                    }
                }
            }
        };

        var result = _validator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == GraphDiagnosticCodes.GraphNodeReferenceNotFound);
    }

    // -----------------------------------------------------------------
    // Edge connectivity
    // -----------------------------------------------------------------

    [Fact]
    public void Validate_Edge_ValidConnection_ReturnsSuccess()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "g1",
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new() { Id = "a", Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference("Svc", "Act") },
                new() { Id = "b", Kind = GraphNodeKinds.Return }
            },
            Edges = new List<GraphEdge>
            {
                new("a", "b", GraphPortNames.Output, GraphPortNames.Input)
            }
        };

        var result = _validator.Validate(doc);
        Assert.True(result.IsValid, string.Join("; ", result.Diagnostics));
    }

    [Fact]
    public void Validate_Edge_MissingSourceNodeId_ReturnsError()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "g1",
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new() { Id = "b", Kind = GraphNodeKinds.Return }
            },
            Edges = new List<GraphEdge>
            {
                new() { SourceNodeId = "", TargetNodeId = "b" }
            }
        };

        var result = _validator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == GraphDiagnosticCodes.MissingEdgeSource);
    }

    [Fact]
    public void Validate_Edge_MissingTargetNodeId_ReturnsError()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "g1",
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new() { Id = "a", Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference("Svc", "Act") }
            },
            Edges = new List<GraphEdge>
            {
                new() { SourceNodeId = "a", TargetNodeId = "" }
            }
        };

        var result = _validator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == GraphDiagnosticCodes.MissingEdgeTarget);
    }

    [Fact]
    public void Validate_Edge_SourceNodeNotFound_ReturnsError()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "g1",
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new() { Id = "b", Kind = GraphNodeKinds.Return }
            },
            Edges = new List<GraphEdge>
            {
                new("ghost_source", "b")
            }
        };

        var result = _validator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == GraphDiagnosticCodes.EdgeSourceNotFound);
    }

    [Fact]
    public void Validate_Edge_TargetNodeNotFound_ReturnsError()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "g1",
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new() { Id = "a", Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference("Svc", "Act") }
            },
            Edges = new List<GraphEdge>
            {
                new("a", "ghost_target")
            }
        };

        var result = _validator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == GraphDiagnosticCodes.EdgeTargetNotFound);
    }

    [Fact]
    public void Validate_Edge_SelfLoop_ReturnsError()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "g1",
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new() { Id = "a", Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference("Svc", "Act") }
            },
            Edges = new List<GraphEdge>
            {
                new("a", "a") // self-loop
            }
        };

        var result = _validator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == GraphDiagnosticCodes.SelfReferencingGraphNode);
    }

    [Fact]
    public void Validate_Edge_DuplicateEdge_ReturnsError()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "g1",
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new() { Id = "a", Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference("Svc", "Act") },
                new() { Id = "b", Kind = GraphNodeKinds.Return }
            },
            Edges = new List<GraphEdge>
            {
                new("a", "b", GraphPortNames.Output, GraphPortNames.Input),
                new("a", "b", GraphPortNames.Output, GraphPortNames.Input) // duplicate
            }
        };

        var result = _validator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == GraphDiagnosticCodes.DuplicateEdge);
    }

    // -----------------------------------------------------------------
    // Cycle detection
    // -----------------------------------------------------------------

    [Fact]
    public void Validate_ProhibitedCycle_TwoNodeCycle_ReturnsError()
    {
        // a → b → a (cycle, no loop node)
        var doc = new AutomationGraphDocument
        {
            Id = "g1",
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new()
                {
                    Id = "a",
                    Kind = GraphNodeKinds.Condition,
                    ControlFlow = new GraphControlFlow
                    {
                        Condition = "x > 0",
                        ThenNodeId = "b",
                        ElseNodeId = "b"
                    }
                },
                new()
                {
                    Id = "b",
                    Kind = GraphNodeKinds.Condition,
                    ControlFlow = new GraphControlFlow
                    {
                        Condition = "y > 0",
                        ThenNodeId = "a",  // creates cycle
                        ElseNodeId = "a"
                    }
                }
            }
        };

        var result = _validator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.CircularDependencyDetected);
    }

    [Fact]
    public void Validate_ValidLoopBackEdge_IsNotFlaggedAsCycle()
    {
        // loop_node → body_node → [back to loop_node via bodyNodeId]
        // This is a valid loop structure; the back-edge is sanctioned.
        var doc = new AutomationGraphDocument
        {
            Id = "g1",
            FormatVersion = "0.1",
            EntrypointNodeId = "loop_node",
            Nodes = new List<AutomationGraphNode>
            {
                new()
                {
                    Id = "loop_node",
                    Kind = GraphNodeKinds.Loop,
                    ControlFlow = new GraphControlFlow
                    {
                        LoopKind = "forEach",
                        BodyNodeId = "body_node",
                        CompletedNodeId = "done_node"
                    }
                },
                new()
                {
                    Id = "body_node",
                    Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference("Svc", "Process")
                },
                new() { Id = "done_node", Kind = GraphNodeKinds.Return }
            },
            Edges = new List<GraphEdge>
            {
                new("loop_node", "body_node", GraphPortNames.Body),
                // Back-edge from body to loop is the iteration back-edge — should be valid
                new("body_node", "loop_node"),
                new("loop_node", "done_node", GraphPortNames.Completed)
            }
        };

        var result = _validator.Validate(doc);
        // Should have no cycle error specifically
        Assert.DoesNotContain(result.Errors, e => e.Code == DiagnosticCodes.CircularDependencyDetected);
    }

    // -----------------------------------------------------------------
    // JSON string and JsonDocument overloads
    // -----------------------------------------------------------------

    [Fact]
    public void Validate_EmptyJsonString_ReturnsError()
    {
        var result = _validator.Validate("");

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == GraphDiagnosticCodes.EmptyGraphDocument);
    }

    [Fact]
    public void Validate_InvalidJsonString_ReturnsError()
    {
        var result = _validator.Validate("{ not valid json");

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == GraphDiagnosticCodes.InvalidGraphJson);
    }

    [Fact]
    public void Validate_NonObjectJson_ReturnsError()
    {
        var result = _validator.Validate("[1, 2, 3]");

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == GraphDiagnosticCodes.InvalidGraphDocumentShape);
    }

    [Fact]
    public void Validate_ValidJsonString_MinimalGraph_ReturnsSuccess()
    {
        string json = """
        {
          "formatVersion": "0.1",
          "id": "valid_graph",
          "nodes": [
            { "id": "n1", "kind": "return" }
          ]
        }
        """;

        var result = _validator.Validate(json);
        Assert.True(result.IsValid, string.Join("; ", result.Diagnostics));
    }
}

