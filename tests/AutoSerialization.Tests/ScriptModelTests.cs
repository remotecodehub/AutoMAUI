using AutoCore;
using AutoSerialization;
using Xunit;

namespace AutoSerialization.Tests;

public sealed class ScriptModelTests
{
    [Fact]
    public void ScriptDocument_DefaultValues_AreExpected()
    {
        var doc = new AutomationScriptDocument
        {
            Id = "test_script"
        };

        Assert.Equal("test_script", doc.Id);
        Assert.Equal(PackageFormatVersion.Current, doc.FormatVersion);
        Assert.Null(doc.Schema);
        Assert.Null(doc.Name);
        Assert.Null(doc.Description);
        Assert.Null(doc.Version);
        Assert.Null(doc.EntrypointNodeId);
        Assert.Null(doc.Variables);
        Assert.Empty(doc.Nodes);
        Assert.Null(doc.Transitions);
        Assert.Null(doc.AdditionalData);
    }

    [Fact]
    public void ScriptDocument_FullProperties_RetainedAccurately()
    {
        var variables = new List<AutomationVariableDeclaration>
        {
            new() { Name = "BatchSize", Type = "int", DefaultValue = 10, Description = "Number of items" }
        };

        var nodes = new List<AutomationScriptNode>
        {
            new()
            {
                Id = "step_1",
                Name = "First Step",
                Description = "Executes initial action",
                Kind = ScriptNodeKinds.Action,
                Order = 1,
                Next = "step_2",
                Service = new ScriptServiceReference("Acme.Pdf", "Extract"),
                Parameters = new Dictionary<string, ScriptParameterValue>
                {
                    ["path"] = ScriptParameterValue.FromLiteral("assets/input.pdf")
                },
                Outputs = new List<ScriptOutputDeclaration>
                {
                    new("extractedText", "string", "MyVar", "The output text")
                }
            }
        };

        var transitions = new List<ScriptTransition>
        {
            new("step_1", "step_2", "next", null)
        };

        var doc = new AutomationScriptDocument
        {
            Schema = "https://automaui.tech/schemas/v0.1/script.json",
            FormatVersion = "0.1",
            Id = "invoice_flow",
            Name = "Invoice Processing Flow",
            Description = "Processes batch invoices",
            Version = "1.0.0",
            EntrypointNodeId = "step_1",
            Variables = variables,
            Nodes = nodes,
            Transitions = transitions
        };

        Assert.Equal("https://automaui.tech/schemas/v0.1/script.json", doc.Schema);
        Assert.Equal("0.1", doc.FormatVersion);
        Assert.Equal("invoice_flow", doc.Id);
        Assert.Equal("Invoice Processing Flow", doc.Name);
        Assert.Equal("Processes batch invoices", doc.Description);
        Assert.Equal("1.0.0", doc.Version);
        Assert.Equal("step_1", doc.EntrypointNodeId);
        Assert.Single(doc.Variables!);
        Assert.Single(doc.Nodes);
        Assert.Single(doc.Transitions!);
    }

    [Fact]
    public void ScriptNode_PropertiesAndDefaults_AreExpected()
    {
        var node = new AutomationScriptNode
        {
            Id = "node_a"
        };

        Assert.Equal("node_a", node.Id);
        Assert.Equal(ScriptNodeKinds.Action, node.Kind);
        Assert.Null(node.Name);
        Assert.Null(node.Description);
        Assert.Null(node.Order);
        Assert.Null(node.Next);
        Assert.Null(node.DependsOn);
        Assert.Null(node.Service);
        Assert.Null(node.Parameters);
        Assert.Null(node.Outputs);
        Assert.Null(node.ControlFlow);
        Assert.Null(node.AdditionalData);
    }

    [Fact]
    public void ScriptServiceReference_InitializesCorrectly()
    {
        var ref1 = new ScriptServiceReference("Acme.Services.Text", "ToUpper", "TextTransform");

        Assert.Equal("Acme.Services.Text", ref1.ServiceId);
        Assert.Equal("ToUpper", ref1.ActionId);
        Assert.Equal("TextTransform", ref1.CapabilityId);

        var ref2 = new ScriptServiceReference
        {
            ServiceId = "Acme.Services.Math",
            ActionId = "Add"
        };
        Assert.Equal("Acme.Services.Math", ref2.ServiceId);
        Assert.Equal("Add", ref2.ActionId);
        Assert.Null(ref2.CapabilityId);
    }

    [Fact]
    public void ScriptParameterValue_DifferentSources_ExposeCorrectFlags()
    {
        var litString = ScriptParameterValue.FromLiteral("hello");
        Assert.True(litString.IsLiteral);
        Assert.False(litString.IsNodeOutputReference);
        Assert.False(litString.IsVariableReference);
        Assert.False(litString.IsSecretReference);
        Assert.False(litString.IsAssetReference);
        Assert.False(litString.IsExpression);
        Assert.Equal("hello", litString.Value);

        var litNum = ScriptParameterValue.FromLiteral(42);
        Assert.True(litNum.IsLiteral);
        Assert.Equal(42, litNum.Value);

        var nodeOut = ScriptParameterValue.FromNodeOutput("step_1", "text");
        Assert.False(nodeOut.IsLiteral);
        Assert.True(nodeOut.IsNodeOutputReference);
        Assert.Equal("step_1", nodeOut.NodeId);
        Assert.Equal("text", nodeOut.Output);

        var variable = ScriptParameterValue.FromVariable("BatchCount");
        Assert.False(variable.IsLiteral);
        Assert.True(variable.IsVariableReference);
        Assert.Equal("BatchCount", variable.Variable);

        var secret = ScriptParameterValue.FromSecret("ApiKey");
        Assert.False(secret.IsLiteral);
        Assert.True(secret.IsSecretReference);
        Assert.Equal("ApiKey", secret.Secret);

        var asset = ScriptParameterValue.FromAsset("templates/invoice.docx");
        Assert.False(asset.IsLiteral);
        Assert.True(asset.IsAssetReference);
        Assert.Equal("templates/invoice.docx", asset.Asset);

        var expr = ScriptParameterValue.FromExpression("count > 0");
        Assert.False(expr.IsLiteral);
        Assert.True(expr.IsExpression);
        Assert.Equal("count > 0", expr.Expression);
    }

    [Fact]
    public void ScriptControlFlow_Properties_RetainedCorrectly()
    {
        var branches = new List<ScriptBranch>
        {
            new() { Case = "approved", TargetNodeId = "post_erp", Description = "Approved route" },
            new() { Case = "rejected", TargetNodeId = "notify_admin", Description = "Rejected route" }
        };

        var cfCondition = new ScriptControlFlow
        {
            Condition = "isValid == true",
            ThenNodeId = "success_step",
            ElseNodeId = "fail_step",
            Branches = branches
        };

        Assert.Equal("isValid == true", cfCondition.Condition);
        Assert.Equal("success_step", cfCondition.ThenNodeId);
        Assert.Equal("fail_step", cfCondition.ElseNodeId);
        Assert.Equal(2, cfCondition.Branches!.Count);

        var cfLoop = new ScriptControlFlow
        {
            LoopKind = "forEach",
            Collection = "Invoices",
            ItemVariable = "currentInvoice",
            IndexVariable = "index",
            BodyNodeId = "process_single_invoice",
            CompletedNodeId = "summarize_batch"
        };

        Assert.Equal("forEach", cfLoop.LoopKind);
        Assert.Equal("Invoices", cfLoop.Collection);
        Assert.Equal("currentInvoice", cfLoop.ItemVariable);
        Assert.Equal("index", cfLoop.IndexVariable);
        Assert.Equal("process_single_invoice", cfLoop.BodyNodeId);
        Assert.Equal("summarize_batch", cfLoop.CompletedNodeId);
    }

    [Fact]
    public void ScriptTransition_Properties_RetainedCorrectly()
    {
        var t1 = new ScriptTransition("start", "step1", "next", null);
        Assert.Equal("start", t1.FromNodeId);
        Assert.Equal("step1", t1.ToNodeId);
        Assert.Equal("next", t1.Port);
        Assert.Null(t1.Condition);

        var t2 = new ScriptTransition
        {
            FromNodeId = "check",
            ToNodeId = "retry",
            Port = "else",
            Condition = "attempts < 3"
        };
        Assert.Equal("check", t2.FromNodeId);
        Assert.Equal("retry", t2.ToNodeId);
        Assert.Equal("else", t2.Port);
        Assert.Equal("attempts < 3", t2.Condition);
    }
}

