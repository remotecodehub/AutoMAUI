using System.Text;
using System.Text.Json;
using AutoSerialization;
using Xunit;

namespace AutoSerialization.Tests;

public sealed class ScriptSerializerTests
{
    [Fact]
    public void Serialize_MinimalScript_GeneratesValidJson()
    {
        var script = new AutomationScriptDocument
        {
            Id = "minimal_script",
            FormatVersion = "0.1",
            Nodes = new List<AutomationScriptNode>
            {
                new()
                {
                    Id = "step_1",
                    Kind = ScriptNodeKinds.Action,
                    Service = new ScriptServiceReference("Acme.Pdf", "Extract")
                }
            }
        };

        string json = AutomationScriptSerializer.Serialize(script);

        Assert.NotNull(json);
        Assert.Contains("\"id\": \"minimal_script\"", json);
        Assert.Contains("\"formatVersion\": \"0.1\"", json);
        Assert.Contains("\"kind\": \"action\"", json);
        Assert.Contains("\"serviceId\": \"Acme.Pdf\"", json);
        Assert.Contains("\"actionId\": \"Extract\"", json);
    }

    [Fact]
    public void Deserialize_MinimalScript_ParsesExpectedModel()
    {
        string json = """
        {
          "formatVersion": "0.1",
          "id": "sample_script",
          "nodes": [
            {
              "id": "node1",
              "kind": "action",
              "service": {
                "serviceId": "Acme.Test",
                "actionId": "DoWork"
              }
            }
          ]
        }
        """;

        var script = AutomationScriptSerializer.Deserialize(json);

        Assert.NotNull(script);
        Assert.Equal("0.1", script.FormatVersion);
        Assert.Equal("sample_script", script.Id);
        Assert.Single(script.Nodes);
        Assert.Equal("node1", script.Nodes[0].Id);
        Assert.Equal("action", script.Nodes[0].Kind);
        Assert.NotNull(script.Nodes[0].Service);
        Assert.Equal("Acme.Test", script.Nodes[0].Service!.ServiceId);
        Assert.Equal("DoWork", script.Nodes[0].Service!.ActionId);
    }

    [Fact]
    public void RoundTrip_ComplexScript_PreservesAllElementsAndSemantics()
    {
        var original = new AutomationScriptDocument
        {
            Schema = "https://automaui.tech/schemas/v0.1/script.json",
            FormatVersion = "0.1",
            Id = "invoice_pipeline",
            Name = "Invoice Processing Pipeline",
            Description = "Reads PDFs, parses line items, conditionally posts to ERP, loops over lines.",
            Version = "1.2.0",
            EntrypointNodeId = "init_step",
            Variables = new List<AutomationVariableDeclaration>
            {
                new() { Name = "ProcessedCount", Type = "int", DefaultValue = 0, Description = "Running counter" },
                new() { Name = "Threshold", Type = "decimal", DefaultValue = 1000.50m, Description = "Approval threshold" }
            },
            Nodes = new List<AutomationScriptNode>
            {
                new()
                {
                    Id = "init_step",
                    Name = "Initialize Batch",
                    Kind = ScriptNodeKinds.Action,
                    Order = 1,
                    Next = "read_document",
                    Service = new ScriptServiceReference("Acme.BatchService", "StartBatch", "Lifecycle"),
                    Parameters = new Dictionary<string, ScriptParameterValue>
                    {
                        ["batchSize"] = ScriptParameterValue.FromLiteral(50),
                        ["dryRun"] = ScriptParameterValue.FromLiteral(false),
                        ["mode"] = ScriptParameterValue.FromLiteral("automatic")
                    },
                    Outputs = new List<ScriptOutputDeclaration>
                    {
                        new("batchId", "string", "CurrentBatchId", "The created batch id")
                    }
                },
                new()
                {
                    Id = "read_document",
                    Name = "Extract PDF Text",
                    Kind = ScriptNodeKinds.Action,
                    Order = 2,
                    DependsOn = new[] { "init_step" },
                    Next = "check_amount",
                    Service = new ScriptServiceReference("Acme.PdfService", "ExtractText"),
                    Parameters = new Dictionary<string, ScriptParameterValue>
                    {
                        ["templateAsset"] = ScriptParameterValue.FromAsset("assets/invoice_template.pdf"),
                        ["secretKey"] = ScriptParameterValue.FromSecret("OcrSecretKey"),
                        ["batchRef"] = ScriptParameterValue.FromNodeOutput("init_step", "batchId"),
                        ["thresholdVal"] = ScriptParameterValue.FromVariable("Threshold")
                    },
                    Outputs = new List<ScriptOutputDeclaration>
                    {
                        new("extractedText", "string"),
                        new("totalAmount", "decimal", "ExtractedAmount")
                    }
                },
                new()
                {
                    Id = "check_amount",
                    Name = "Evaluate Amount Threshold",
                    Kind = ScriptNodeKinds.Condition,
                    Order = 3,
                    DependsOn = new[] { "read_document" },
                    ControlFlow = new ScriptControlFlow
                    {
                        Condition = "ExtractedAmount >= Threshold",
                        ThenNodeId = "post_erp",
                        ElseNodeId = "request_review",
                        Branches = new List<ScriptBranch>
                        {
                            new() { Case = "vip", TargetNodeId = "fast_track_erp", Description = "VIP customer auto-route" }
                        }
                    }
                },
                new()
                {
                    Id = "post_erp",
                    Name = "Post Approved Record to ERP",
                    Kind = ScriptNodeKinds.Action,
                    Order = 4,
                    Next = "loop_line_items",
                    Service = new ScriptServiceReference("Acme.ErpService", "CreateInvoiceRecord"),
                    Parameters = new Dictionary<string, ScriptParameterValue>
                    {
                        ["amount"] = ScriptParameterValue.FromNodeOutput("read_document", "totalAmount"),
                        ["calcExpr"] = ScriptParameterValue.FromExpression("ExtractedAmount * 1.1")
                    }
                },
                new()
                {
                    Id = "request_review",
                    Name = "Request Manual Review",
                    Kind = ScriptNodeKinds.Action,
                    Order = 4,
                    Next = "finish",
                    Service = new ScriptServiceReference("Acme.NotificationService", "SendAlert"),
                    Parameters = new Dictionary<string, ScriptParameterValue>
                    {
                        ["channel"] = ScriptParameterValue.FromLiteral("finance-alerts")
                    }
                },
                new()
                {
                    Id = "fast_track_erp",
                    Name = "Fast Track ERP Posting",
                    Kind = ScriptNodeKinds.Action,
                    Order = 4,
                    Next = "loop_line_items",
                    Service = new ScriptServiceReference("Acme.ErpService", "FastTrack")
                },
                new()
                {
                    Id = "loop_line_items",
                    Name = "Iterate Invoice Items",
                    Kind = ScriptNodeKinds.Loop,
                    Order = 5,
                    ControlFlow = new ScriptControlFlow
                    {
                        LoopKind = "forEach",
                        Collection = "LineItems",
                        ItemVariable = "item",
                        IndexVariable = "idx",
                        BodyNodeId = "process_single_item",
                        CompletedNodeId = "finish"
                    }
                },
                new()
                {
                    Id = "process_single_item",
                    Name = "Process Single Line Item",
                    Kind = ScriptNodeKinds.Action,
                    Service = new ScriptServiceReference("Acme.ErpService", "PostLineItem"),
                    Parameters = new Dictionary<string, ScriptParameterValue>
                    {
                        ["itemData"] = ScriptParameterValue.FromVariable("item")
                    }
                },
                new()
                {
                    Id = "finish",
                    Name = "Terminate Script",
                    Kind = ScriptNodeKinds.Return,
                    Order = 6
                }
            },
            Transitions = new List<ScriptTransition>
            {
                new("init_step", "read_document", "next"),
                new("check_amount", "post_erp", "then"),
                new("check_amount", "request_review", "else")
            }
        };

        // Model -> JSON
        string json = AutomationScriptSerializer.Serialize(original);
        Assert.NotNull(json);

        // JSON -> Model
        var restored = AutomationScriptSerializer.Deserialize(json);
        Assert.NotNull(restored);

        // Verify top-level metadata
        Assert.Equal(original.Schema, restored.Schema);
        Assert.Equal(original.FormatVersion, restored.FormatVersion);
        Assert.Equal(original.Id, restored.Id);
        Assert.Equal(original.Name, restored.Name);
        Assert.Equal(original.Description, restored.Description);
        Assert.Equal(original.Version, restored.Version);
        Assert.Equal(original.EntrypointNodeId, restored.EntrypointNodeId);

        // Verify variables
        Assert.NotNull(restored.Variables);
        Assert.Equal(original.Variables!.Count, restored.Variables.Count);
        Assert.Equal(original.Variables[0].Name, restored.Variables[0].Name);
        Assert.Equal(original.Variables[0].Type, restored.Variables[0].Type);

        // Verify nodes count & identities
        Assert.Equal(original.Nodes.Count, restored.Nodes.Count);
        for (int i = 0; i < original.Nodes.Count; i++)
        {
            var origNode = original.Nodes[i];
            var restNode = restored.Nodes[i];

            Assert.Equal(origNode.Id, restNode.Id);
            Assert.Equal(origNode.Name, restNode.Name);
            Assert.Equal(origNode.Kind, restNode.Kind);
            Assert.Equal(origNode.Order, restNode.Order);
            Assert.Equal(origNode.Next, restNode.Next);

            if (origNode.DependsOn != null)
            {
                Assert.NotNull(restNode.DependsOn);
                Assert.Equal(origNode.DependsOn, restNode.DependsOn);
            }

            if (origNode.Service != null)
            {
                Assert.NotNull(restNode.Service);
                Assert.Equal(origNode.Service.ServiceId, restNode.Service!.ServiceId);
                Assert.Equal(origNode.Service.ActionId, restNode.Service.ActionId);
                Assert.Equal(origNode.Service.CapabilityId, restNode.Service.CapabilityId);
            }

            if (origNode.Parameters != null)
            {
                Assert.NotNull(restNode.Parameters);
                foreach (var (k, v) in origNode.Parameters)
                {
                    Assert.True(restNode.Parameters.ContainsKey(k));
                    var restVal = restNode.Parameters[k];
                    Assert.Equal(v.NodeId, restVal.NodeId);
                    Assert.Equal(v.Output, restVal.Output);
                    Assert.Equal(v.Variable, restVal.Variable);
                    Assert.Equal(v.Secret, restVal.Secret);
                    Assert.Equal(v.Asset, restVal.Asset);
                    Assert.Equal(v.Expression, restVal.Expression);
                }
            }

            if (origNode.ControlFlow != null)
            {
                Assert.NotNull(restNode.ControlFlow);
                Assert.Equal(origNode.ControlFlow.Condition, restNode.ControlFlow!.Condition);
                Assert.Equal(origNode.ControlFlow.ThenNodeId, restNode.ControlFlow.ThenNodeId);
                Assert.Equal(origNode.ControlFlow.ElseNodeId, restNode.ControlFlow.ElseNodeId);
                Assert.Equal(origNode.ControlFlow.LoopKind, restNode.ControlFlow.LoopKind);
                Assert.Equal(origNode.ControlFlow.Collection, restNode.ControlFlow.Collection);
                Assert.Equal(origNode.ControlFlow.BodyNodeId, restNode.ControlFlow.BodyNodeId);
                Assert.Equal(origNode.ControlFlow.CompletedNodeId, restNode.ControlFlow.CompletedNodeId);
            }
        }

        // Verify transitions
        Assert.NotNull(restored.Transitions);
        Assert.Equal(original.Transitions!.Count, restored.Transitions.Count);
        Assert.Equal(original.Transitions[0].FromNodeId, restored.Transitions[0].FromNodeId);
        Assert.Equal(original.Transitions[0].ToNodeId, restored.Transitions[0].ToNodeId);

        // Second serialization round-trip (JSON -> Model -> JSON)
        string json2 = AutomationScriptSerializer.Serialize(restored);
        Assert.Equal(json, json2);
    }

    [Fact]
    public void ServiceReference_StringShorthand_DeserializesCorrectly()
    {
        string json = """
        {
          "formatVersion": "0.1",
          "id": "shorthand_test",
          "nodes": [
            {
              "id": "s1",
              "kind": "action",
              "service": "Acme.Services.Email/SendNotification"
            },
            {
              "id": "s2",
              "kind": "action",
              "service": "Acme.Services.Logger.LogInfo"
            }
          ]
        }
        """;

        var script = AutomationScriptSerializer.Deserialize(json);

        Assert.Equal(2, script.Nodes.Count);
        Assert.Equal("Acme.Services.Email", script.Nodes[0].Service!.ServiceId);
        Assert.Equal("SendNotification", script.Nodes[0].Service!.ActionId);

        Assert.Equal("Acme.Services.Logger", script.Nodes[1].Service!.ServiceId);
        Assert.Equal("LogInfo", script.Nodes[1].Service!.ActionId);
    }

    [Fact]
    public void OutputDeclarations_StringShorthand_DeserializesCorrectly()
    {
        string json = """
        {
          "formatVersion": "0.1",
          "id": "outputs_test",
          "nodes": [
            {
              "id": "s1",
              "kind": "action",
              "service": "Acme.Test/Work",
              "outputs": [ "result", "status" ]
            }
          ]
        }
        """;

        var script = AutomationScriptSerializer.Deserialize(json);

        Assert.Single(script.Nodes);
        Assert.NotNull(script.Nodes[0].Outputs);
        Assert.Equal(2, script.Nodes[0].Outputs!.Count);
        Assert.Equal("result", script.Nodes[0].Outputs![0].Name);
        Assert.Equal("status", script.Nodes[0].Outputs![1].Name);
    }

    [Fact]
    public void TryDeserialize_ValidJson_ReturnsTrueAndScript()
    {
        string json = """
        {
          "formatVersion": "0.1",
          "id": "valid_script",
          "nodes": [ { "id": "n1", "kind": "action", "service": "A/B" } ]
        }
        """;

        bool ok = AutomationScriptSerializer.TryDeserialize(json, out var script, out var diags);

        Assert.True(ok);
        Assert.NotNull(script);
        Assert.Empty(diags.Diagnostics);
        Assert.Equal("valid_script", script.Id);
    }

    [Fact]
    public void TryDeserialize_InvalidJson_ReturnsFalseAndDiagnostic()
    {
        string badJson = "{ invalid json content }";

        bool ok = AutomationScriptSerializer.TryDeserialize(badJson, out var script, out var diags);

        Assert.False(ok);
        Assert.Null(script);
        Assert.Contains(diags.Diagnostics, d => d.Code == ScriptDiagnosticCodes.InvalidScriptJson);
    }

    [Fact]
    public void TryDeserialize_EmptyString_ReturnsFalseAndDiagnostic()
    {
        bool ok = AutomationScriptSerializer.TryDeserialize("   ", out var script, out var diags);

        Assert.False(ok);
        Assert.Null(script);
        Assert.Contains(diags.Diagnostics, d => d.Code == ScriptDiagnosticCodes.EmptyScriptDocument);
    }

    [Fact]
    public void TryDeserialize_ArrayRoot_ReturnsFalseAndShapeDiagnostic()
    {
        bool ok = AutomationScriptSerializer.TryDeserialize("[1, 2, 3]", out var script, out var diags);

        Assert.False(ok);
        Assert.Null(script);
        Assert.Contains(diags.Diagnostics, d => d.Code == ScriptDiagnosticCodes.InvalidScriptDocumentShape);
    }

    [Fact]
    public void StreamSerialization_RoundTripsSuccessfully()
    {
        var original = new AutomationScriptDocument
        {
            Id = "stream_script",
            FormatVersion = "0.1",
            Nodes = new List<AutomationScriptNode>
            {
                new() { Id = "step_1", Kind = ScriptNodeKinds.Action, Service = new ScriptServiceReference("A", "B") }
            }
        };

        using var ms = new MemoryStream();
        AutomationScriptSerializer.Serialize(ms, original);
        ms.Position = 0;

        var restored = AutomationScriptSerializer.Deserialize(ms);
        Assert.NotNull(restored);
        Assert.Equal("stream_script", restored.Id);
        Assert.Single(restored.Nodes);

        ms.Position = 0;
        bool ok = AutomationScriptSerializer.TryDeserialize(ms, out var tryRestored, out var diags);
        Assert.True(ok);
        Assert.NotNull(tryRestored);
        Assert.Empty(diags.Diagnostics);
        Assert.Equal("stream_script", tryRestored.Id);
    }
}

