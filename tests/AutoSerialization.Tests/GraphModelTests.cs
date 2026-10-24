using AutoCore;
using AutoSerialization;
using Xunit;

namespace AutoSerialization.Tests;

/// <summary>
/// Tests for the AutomationGraphDocument and AutomationGraphNode model properties and defaults.
/// </summary>
public sealed class GraphModelTests
{
    // -----------------------------------------------------------------
    // AutomationGraphDocument — defaults
    // -----------------------------------------------------------------

    [Fact]
    public void GraphDocument_DefaultValues_AreExpected()
    {
        var doc = new AutomationGraphDocument
        {
            Id = "test_graph"
        };

        Assert.Equal("test_graph", doc.Id);
        Assert.Equal(PackageFormatVersion.Current, doc.FormatVersion);
        Assert.Null(doc.Schema);
        Assert.Null(doc.Name);
        Assert.Null(doc.Description);
        Assert.Null(doc.Version);
        Assert.Null(doc.EntrypointNodeId);
        Assert.Empty(doc.Nodes);
        Assert.Empty(doc.Edges);
        Assert.Null(doc.AdditionalData);
    }

    [Fact]
    public void GraphDocument_FullProperties_RetainedAccurately()
    {
        var nodes = new List<AutomationGraphNode>
        {
            new()
            {
                Id = "step_1",
                Name = "Extract PDF",
                Kind = GraphNodeKinds.Action,
                Service = new GraphServiceReference("Acme.Pdf", "Extract", "DocumentProcessing")
            }
        };

        var edges = new List<GraphEdge>
        {
            new("step_1", "step_2", GraphPortNames.Output, GraphPortNames.Input)
        };

        var doc = new AutomationGraphDocument
        {
            Schema = "https://automaui.tech/schemas/v0.1/graph.json",
            FormatVersion = "0.1",
            Id = "invoice_workflow",
            Name = "Invoice Workflow",
            Description = "Processes batch invoices",
            Version = "1.0.0",
            EntrypointNodeId = "step_1",
            Nodes = nodes,
            Edges = edges
        };

        Assert.Equal("https://automaui.tech/schemas/v0.1/graph.json", doc.Schema);
        Assert.Equal("0.1", doc.FormatVersion);
        Assert.Equal("invoice_workflow", doc.Id);
        Assert.Equal("Invoice Workflow", doc.Name);
        Assert.Equal("Processes batch invoices", doc.Description);
        Assert.Equal("1.0.0", doc.Version);
        Assert.Equal("step_1", doc.EntrypointNodeId);
        Assert.Single(doc.Nodes);
        Assert.Single(doc.Edges);
    }

    // -----------------------------------------------------------------
    // AutomationGraphNode
    // -----------------------------------------------------------------

    [Fact]
    public void GraphNode_DefaultValues_AreExpected()
    {
        var node = new AutomationGraphNode { Id = "node_a" };

        Assert.Equal("node_a", node.Id);
        Assert.Equal(GraphNodeKinds.Action, node.Kind);
        Assert.Null(node.Name);
        Assert.Null(node.Description);
        Assert.Null(node.Service);
        Assert.Null(node.Property);
        Assert.Null(node.Variable);
        Assert.Null(node.ControlFlow);
        Assert.Null(node.AdditionalData);
    }

    [Fact]
    public void GraphNode_ActionKind_ServiceReference_IsPreserved()
    {
        var node = new AutomationGraphNode
        {
            Id = "extract_text",
            Kind = GraphNodeKinds.Action,
            Service = new GraphServiceReference("Acme.Pdf", "ExtractText", "DocumentProcessing")
        };

        Assert.Equal(GraphNodeKinds.Action, node.Kind);
        Assert.NotNull(node.Service);
        Assert.Equal("Acme.Pdf", node.Service!.ServiceId);
        Assert.Equal("ExtractText", node.Service.ActionId);
        Assert.Equal("DocumentProcessing", node.Service.CapabilityId);
    }

    [Fact]
    public void GraphNode_PropertyKind_PropertyReference_IsPreserved()
    {
        var node = new AutomationGraphNode
        {
            Id = "read_path",
            Kind = GraphNodeKinds.Property,
            Property = new GraphPropertyReference("OutputPath", "Acme.Pdf", null, "string")
        };

        Assert.Equal(GraphNodeKinds.Property, node.Kind);
        Assert.NotNull(node.Property);
        Assert.Equal("OutputPath", node.Property!.PropertyId);
        Assert.Equal("Acme.Pdf", node.Property.ServiceId);
        Assert.Equal("string", node.Property.TypeHint);
    }

    [Fact]
    public void GraphNode_VariableKinds_VariableReference_IsPreserved()
    {
        var readNode = new AutomationGraphNode
        {
            Id = "read_count",
            Kind = GraphNodeKinds.VariableRead,
            Variable = new GraphVariableReference("BatchCount", "int")
        };

        var writeNode = new AutomationGraphNode
        {
            Id = "write_count",
            Kind = GraphNodeKinds.VariableWrite,
            Variable = new GraphVariableReference("BatchCount")
        };

        Assert.Equal(GraphNodeKinds.VariableRead, readNode.Kind);
        Assert.Equal("BatchCount", readNode.Variable!.VariableName);
        Assert.Equal("int", readNode.Variable.TypeHint);

        Assert.Equal(GraphNodeKinds.VariableWrite, writeNode.Kind);
        Assert.Equal("BatchCount", writeNode.Variable!.VariableName);
        Assert.Null(writeNode.Variable.TypeHint);
    }

    [Fact]
    public void GraphNode_ConditionKind_ControlFlow_IsPreserved()
    {
        var node = new AutomationGraphNode
        {
            Id = "check_approval",
            Kind = GraphNodeKinds.Condition,
            ControlFlow = new GraphControlFlow
            {
                Condition = "total < 5000",
                ThenNodeId = "post_erp",
                ElseNodeId = "request_approval"
            }
        };

        Assert.Equal(GraphNodeKinds.Condition, node.Kind);
        Assert.NotNull(node.ControlFlow);
        Assert.Equal("total < 5000", node.ControlFlow!.Condition);
        Assert.Equal("post_erp", node.ControlFlow.ThenNodeId);
        Assert.Equal("request_approval", node.ControlFlow.ElseNodeId);
    }

    [Fact]
    public void GraphNode_LoopKind_ControlFlow_IsPreserved()
    {
        var node = new AutomationGraphNode
        {
            Id = "process_items",
            Kind = GraphNodeKinds.Loop,
            ControlFlow = new GraphControlFlow
            {
                LoopKind = "forEach",
                Collection = "Invoices",
                ItemVariable = "currentInvoice",
                IndexVariable = "idx",
                BodyNodeId = "process_single",
                CompletedNodeId = "summarize"
            }
        };

        Assert.Equal("forEach", node.ControlFlow!.LoopKind);
        Assert.Equal("Invoices", node.ControlFlow.Collection);
        Assert.Equal("currentInvoice", node.ControlFlow.ItemVariable);
        Assert.Equal("idx", node.ControlFlow.IndexVariable);
        Assert.Equal("process_single", node.ControlFlow.BodyNodeId);
        Assert.Equal("summarize", node.ControlFlow.CompletedNodeId);
    }

    // -----------------------------------------------------------------
    // GraphEdge
    // -----------------------------------------------------------------

    [Fact]
    public void GraphEdge_FullConstructor_PropertiesRetained()
    {
        var edge = new GraphEdge("source_node", "target_node", GraphPortNames.Then, GraphPortNames.Input, "my-edge");

        Assert.Equal("source_node", edge.SourceNodeId);
        Assert.Equal("target_node", edge.TargetNodeId);
        Assert.Equal(GraphPortNames.Then, edge.SourcePort);
        Assert.Equal(GraphPortNames.Input, edge.TargetPort);
        Assert.Equal("my-edge", edge.Label);
    }

    [Fact]
    public void GraphEdge_DefaultConstructor_IsEmptyButUsable()
    {
        var edge = new GraphEdge
        {
            SourceNodeId = "a",
            TargetNodeId = "b"
        };

        Assert.Equal("a", edge.SourceNodeId);
        Assert.Equal("b", edge.TargetNodeId);
        Assert.Null(edge.SourcePort);
        Assert.Null(edge.TargetPort);
        Assert.Null(edge.Label);
    }

    // -----------------------------------------------------------------
    // GraphNodeKinds
    // -----------------------------------------------------------------

    [Theory]
    [InlineData(GraphNodeKinds.Action)]
    [InlineData(GraphNodeKinds.Property)]
    [InlineData(GraphNodeKinds.VariableRead)]
    [InlineData(GraphNodeKinds.VariableWrite)]
    [InlineData(GraphNodeKinds.Sequence)]
    [InlineData(GraphNodeKinds.Condition)]
    [InlineData(GraphNodeKinds.Loop)]
    [InlineData(GraphNodeKinds.Return)]
    [InlineData(GraphNodeKinds.Terminate)]
    public void GraphNodeKinds_All_ContainsEachStandardKind(string kind)
    {
        Assert.Contains(kind, GraphNodeKinds.All);
    }

    [Fact]
    public void GraphNodeKinds_Groups_AreSubsetsOfAll()
    {
        foreach (var kind in GraphNodeKinds.ControlFlow)
            Assert.Contains(kind, GraphNodeKinds.All);

        foreach (var kind in GraphNodeKinds.Method)
            Assert.Contains(kind, GraphNodeKinds.All);

        foreach (var kind in GraphNodeKinds.PropertyGroup)
            Assert.Contains(kind, GraphNodeKinds.All);

        foreach (var kind in GraphNodeKinds.Variable)
            Assert.Contains(kind, GraphNodeKinds.All);
    }

    [Theory]
    [InlineData("forEach")]
    [InlineData("while")]
    [InlineData("repeat")]
    public void GraphNodeKinds_LoopKinds_ContainsExpected(string loopKind)
    {
        Assert.Contains(loopKind, GraphNodeKinds.LoopKinds);
    }

    // -----------------------------------------------------------------
    // GraphPortNames
    // -----------------------------------------------------------------

    [Theory]
    [InlineData(GraphPortNames.Input)]
    [InlineData(GraphPortNames.Output)]
    [InlineData(GraphPortNames.Next)]
    [InlineData(GraphPortNames.Then)]
    [InlineData(GraphPortNames.Else)]
    [InlineData(GraphPortNames.Body)]
    [InlineData(GraphPortNames.Completed)]
    [InlineData(GraphPortNames.Value)]
    public void GraphPortNames_All_ContainsEachStandardPort(string port)
    {
        Assert.Contains(port, GraphPortNames.All);
    }

    // -----------------------------------------------------------------
    // GraphBranch
    // -----------------------------------------------------------------

    [Fact]
    public void GraphBranch_Properties_AreRetained()
    {
        var branch = new GraphBranch
        {
            Case = "approved",
            TargetNodeId = "post_erp",
            Description = "Approved workflow route"
        };

        Assert.Equal("approved", branch.Case);
        Assert.Equal("post_erp", branch.TargetNodeId);
        Assert.Equal("Approved workflow route", branch.Description);
    }

    // -----------------------------------------------------------------
    // GraphServiceReference
    // -----------------------------------------------------------------

    [Fact]
    public void GraphServiceReference_Constructor_SetsProperties()
    {
        var ref1 = new GraphServiceReference("Acme.Pdf", "Extract", "DocProcessing");
        Assert.Equal("Acme.Pdf", ref1.ServiceId);
        Assert.Equal("Extract", ref1.ActionId);
        Assert.Equal("DocProcessing", ref1.CapabilityId);

        var ref2 = new GraphServiceReference("Acme.Ocr", "Recognize");
        Assert.Equal("Acme.Ocr", ref2.ServiceId);
        Assert.Equal("Recognize", ref2.ActionId);
        Assert.Null(ref2.CapabilityId);
    }

    // -----------------------------------------------------------------
    // Control-flow structures
    // -----------------------------------------------------------------

    [Fact]
    public void GraphControlFlow_MultiBranch_IsPreserved()
    {
        var cf = new GraphControlFlow
        {
            Condition = "status",
            Branches = new List<GraphBranch>
            {
                new() { Case = "approved", TargetNodeId = "approve_node" },
                new() { Case = "rejected", TargetNodeId = "reject_node" },
                new() { Case = "default", TargetNodeId = "default_node" }
            }
        };

        Assert.Equal(3, cf.Branches!.Count);
        Assert.Equal("approved", cf.Branches[0].Case);
        Assert.Equal("approve_node", cf.Branches[0].TargetNodeId);
    }
}

