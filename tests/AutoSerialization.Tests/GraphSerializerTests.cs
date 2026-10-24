using AutoCore;
using AutoSerialization;
using Xunit;

namespace AutoSerialization.Tests;

/// <summary>
/// Tests for AutomationGraphSerializer: serialize, deserialize, round-trip, and determinism.
/// </summary>
public sealed class GraphSerializerTests
{
    // -----------------------------------------------------------------
    // Serialize
    // -----------------------------------------------------------------

    [Fact]
    public void Serialize_ValidDocument_ProducesNonEmptyJson()
    {
        var doc = CreateMinimalValidGraph();
        string json = AutomationGraphSerializer.Serialize(doc);

        Assert.False(string.IsNullOrWhiteSpace(json));
        Assert.Contains("\"formatVersion\"", json);
        Assert.Contains("\"id\"", json);
        Assert.Contains("\"nodes\"", json);
    }

    [Fact]
    public void Serialize_NullDocument_ThrowsArgumentNull()
    {
        Assert.Throws<ArgumentNullException>(() => AutomationGraphSerializer.Serialize(null!));
    }

    [Fact]
    public void Serialize_NullOptionalFields_AreOmitted()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "minimal",
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new() { Id = "n1", Kind = GraphNodeKinds.Return }
            }
        };

        string json = AutomationGraphSerializer.Serialize(doc);

        Assert.DoesNotContain("\"name\"", json);
        Assert.DoesNotContain("\"description\"", json);
        Assert.DoesNotContain("\"version\"", json);
        Assert.DoesNotContain("\"entrypointNodeId\"", json);
    }

    // -----------------------------------------------------------------
    // Deserialize
    // -----------------------------------------------------------------

    [Fact]
    public void Deserialize_ValidJson_ProducesExpectedModel()
    {
        string json = """
        {
          "formatVersion": "0.1",
          "id": "test_graph",
          "name": "Test Graph",
          "entrypointNodeId": "start",
          "nodes": [
            {
              "id": "start",
              "kind": "action",
              "service": {
                "serviceId": "Acme.Pdf",
                "actionId": "Extract"
              }
            }
          ],
          "edges": [
            {
              "sourceNodeId": "start",
              "targetNodeId": "end",
              "sourcePort": "output"
            }
          ]
        }
        """;

        var doc = AutomationGraphSerializer.Deserialize(json);

        Assert.Equal("0.1", doc.FormatVersion);
        Assert.Equal("test_graph", doc.Id);
        Assert.Equal("Test Graph", doc.Name);
        Assert.Equal("start", doc.EntrypointNodeId);
        Assert.Single(doc.Nodes);
        Assert.Equal("start", doc.Nodes[0].Id);
        Assert.Equal("action", doc.Nodes[0].Kind);
        Assert.NotNull(doc.Nodes[0].Service);
        Assert.Equal("Acme.Pdf", doc.Nodes[0].Service!.ServiceId);
        Assert.Single(doc.Edges);
        Assert.Equal("start", doc.Edges[0].SourceNodeId);
        Assert.Equal("end", doc.Edges[0].TargetNodeId);
        Assert.Equal("output", doc.Edges[0].SourcePort);
    }

    [Fact]
    public void Deserialize_EmptyString_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => AutomationGraphSerializer.Deserialize(""));
        Assert.Throws<ArgumentException>(() => AutomationGraphSerializer.Deserialize("   "));
    }

    [Fact]
    public void Deserialize_InvalidJson_ThrowsJsonException()
    {
        Assert.Throws<System.Text.Json.JsonException>(
            () => AutomationGraphSerializer.Deserialize("{ not valid json"));
    }

    // -----------------------------------------------------------------
    // Round-trip
    // -----------------------------------------------------------------

    [Fact]
    public void RoundTrip_FullGraph_PreservesAllFields()
    {
        var doc = CreateFullGraph();
        string json = AutomationGraphSerializer.Serialize(doc);
        var restored = AutomationGraphSerializer.Deserialize(json);

        Assert.Equal(doc.FormatVersion, restored.FormatVersion);
        Assert.Equal(doc.Id, restored.Id);
        Assert.Equal(doc.Name, restored.Name);
        Assert.Equal(doc.Description, restored.Description);
        Assert.Equal(doc.Version, restored.Version);
        Assert.Equal(doc.EntrypointNodeId, restored.EntrypointNodeId);
        Assert.Equal(doc.Nodes.Count, restored.Nodes.Count);
        Assert.Equal(doc.Edges.Count, restored.Edges.Count);

        // Verify nodes
        for (int i = 0; i < doc.Nodes.Count; i++)
        {
            Assert.Equal(doc.Nodes[i].Id, restored.Nodes[i].Id);
            Assert.Equal(doc.Nodes[i].Kind, restored.Nodes[i].Kind);
        }
    }

    [Fact]
    public void RoundTrip_ActionNode_ServiceReference_IsPreserved()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "svc_graph",
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new()
                {
                    Id = "do_action",
                    Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference("Acme.Pdf", "Extract", "DocProcessing")
                }
            }
        };

        var restored = AutomationGraphSerializer.Deserialize(AutomationGraphSerializer.Serialize(doc));
        var node = restored.Nodes[0];

        Assert.Equal("Acme.Pdf", node.Service!.ServiceId);
        Assert.Equal("Extract", node.Service.ActionId);
        Assert.Equal("DocProcessing", node.Service.CapabilityId);
    }

    [Fact]
    public void RoundTrip_PropertyNode_IsPreserved()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "prop_graph",
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new()
                {
                    Id = "read_prop",
                    Kind = GraphNodeKinds.Property,
                    Property = new GraphPropertyReference("OutputPath", "Acme.Pdf", null, "string")
                }
            }
        };

        var restored = AutomationGraphSerializer.Deserialize(AutomationGraphSerializer.Serialize(doc));
        var node = restored.Nodes[0];

        Assert.Equal("OutputPath", node.Property!.PropertyId);
        Assert.Equal("Acme.Pdf", node.Property.ServiceId);
        Assert.Equal("string", node.Property.TypeHint);
    }

    [Fact]
    public void RoundTrip_VariableNode_IsPreserved()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "var_graph",
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new()
                {
                    Id = "read_var",
                    Kind = GraphNodeKinds.VariableRead,
                    Variable = new GraphVariableReference("BatchCount", "int")
                }
            }
        };

        var restored = AutomationGraphSerializer.Deserialize(AutomationGraphSerializer.Serialize(doc));
        var node = restored.Nodes[0];

        Assert.Equal("BatchCount", node.Variable!.VariableName);
        Assert.Equal("int", node.Variable.TypeHint);
    }

    [Fact]
    public void RoundTrip_ConditionNode_ControlFlow_IsPreserved()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "cond_graph",
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new()
                {
                    Id = "check",
                    Kind = GraphNodeKinds.Condition,
                    ControlFlow = new GraphControlFlow
                    {
                        Condition = "total < 5000",
                        ThenNodeId = "approve",
                        ElseNodeId = "reject"
                    }
                },
                new() { Id = "approve", Kind = GraphNodeKinds.Return },
                new() { Id = "reject", Kind = GraphNodeKinds.Terminate }
            }
        };

        var restored = AutomationGraphSerializer.Deserialize(AutomationGraphSerializer.Serialize(doc));
        var cf = restored.Nodes[0].ControlFlow;

        Assert.Equal("total < 5000", cf!.Condition);
        Assert.Equal("approve", cf.ThenNodeId);
        Assert.Equal("reject", cf.ElseNodeId);
    }

    [Fact]
    public void RoundTrip_LoopNode_ControlFlow_IsPreserved()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "loop_graph",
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
                        Collection = "Invoices",
                        ItemVariable = "invoice",
                        BodyNodeId = "body_node",
                        CompletedNodeId = "done_node"
                    }
                },
                new() { Id = "body_node", Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference("Svc", "Process") },
                new() { Id = "done_node", Kind = GraphNodeKinds.Return }
            }
        };

        var restored = AutomationGraphSerializer.Deserialize(AutomationGraphSerializer.Serialize(doc));
        var cf = restored.Nodes[0].ControlFlow;

        Assert.Equal("forEach", cf!.LoopKind);
        Assert.Equal("Invoices", cf.Collection);
        Assert.Equal("invoice", cf.ItemVariable);
        Assert.Equal("body_node", cf.BodyNodeId);
        Assert.Equal("done_node", cf.CompletedNodeId);
    }

    // -----------------------------------------------------------------
    // Determinism
    // -----------------------------------------------------------------

    [Fact]
    public void Serialize_SameDocument_ProducesIdenticalOutput()
    {
        var doc = CreateFullGraph();
        string json1 = AutomationGraphSerializer.Serialize(doc);
        string json2 = AutomationGraphSerializer.Serialize(doc);

        Assert.Equal(json1, json2);
    }

    // -----------------------------------------------------------------
    // Security: no runtime data in output
    // -----------------------------------------------------------------

    [Fact]
    public void Serialize_DoesNotContainRuntimeOrUiIdentifiers()
    {
        var doc = CreateFullGraph();
        string json = AutomationGraphSerializer.Serialize(doc);

        Assert.DoesNotContain("cytoscape", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Microsoft.Maui", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("blazor", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("mudblazor", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("runtimeState", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("delegate", json, StringComparison.OrdinalIgnoreCase);
    }

    // -----------------------------------------------------------------
    // Helpers
    // -----------------------------------------------------------------

    private static AutomationGraphDocument CreateMinimalValidGraph() =>
        new()
        {
            Id = "minimal_graph",
            FormatVersion = "0.1",
            Nodes = new List<AutomationGraphNode>
            {
                new() { Id = "n1", Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference("Svc", "Act") }
            }
        };

    private static AutomationGraphDocument CreateFullGraph() =>
        new()
        {
            Schema = "https://automaui.tech/schemas/v0.1/graph.json",
            FormatVersion = "0.1",
            Id = "full_invoice_graph",
            Name = "Invoice Processing Graph",
            Description = "Extracts and posts invoices",
            Version = "1.0.0",
            EntrypointNodeId = "extract",
            Nodes = new List<AutomationGraphNode>
            {
                new()
                {
                    Id = "extract",
                    Name = "Extract PDF",
                    Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference("Acme.Pdf", "Extract", "DocProcessing")
                },
                new()
                {
                    Id = "check_total",
                    Kind = GraphNodeKinds.Condition,
                    ControlFlow = new GraphControlFlow
                    {
                        Condition = "total < 5000",
                        ThenNodeId = "post_erp",
                        ElseNodeId = "request_approval"
                    }
                },
                new() { Id = "post_erp", Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference("Acme.Erp", "Create") },
                new() { Id = "request_approval", Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference("Acme.Notification", "Send") },
                new() { Id = "finish", Kind = GraphNodeKinds.Return }
            },
            Edges = new List<GraphEdge>
            {
                new("extract", "check_total", GraphPortNames.Output, GraphPortNames.Input),
                new("check_total", "post_erp", GraphPortNames.Then),
                new("check_total", "request_approval", GraphPortNames.Else),
                new("post_erp", "finish", GraphPortNames.Next),
                new("request_approval", "finish", GraphPortNames.Next)
            }
        };
}

