using AutoPackages.Abstractions.Metadata;
using Xunit;

namespace AutoSerialization.Tests;

public class ExpressionGraphIntegrationTests
{
    private readonly AutomationGraphValidator _validator = new();

    private static AutomationTypeRegistry CreateBillingTypeRegistry()
    {
        var registry = new AutomationTypeRegistry();
        registry.RegisterVariable("Threshold", AutomationTypeDescriptor.Double);
        registry.RegisterVariable("NullableFlag", AutomationTypeDescriptor.NullableBoolean);
        registry.RegisterVariable("InvoiceList", AutomationTypeDescriptor.CollectionOf(AutomationTypeDescriptor.Structured("Billing", "Invoice")));
        registry.RegisterVariable("NullableInvoiceList", AutomationTypeDescriptor.CollectionOf(AutomationTypeDescriptor.String).WithNullability(true));

        registry.RegisterStructuredType(new StructuredTypeDescriptor(
            "Billing",
            "Invoice",
            "1.0",
            properties: new[]
            {
                new StructuredTypePropertyDescriptor("Total", AutomationTypeDescriptor.Double),
                new StructuredTypePropertyDescriptor("Status", AutomationTypeDescriptor.String),
                new StructuredTypePropertyDescriptor("IsApproved", AutomationTypeDescriptor.Boolean)
            }));

        registry.RegisterService(new ServiceDescriptor(
            "BillingService",
            "Billing Service",
            Actions: new[]
            {
                new ActionDescriptor(
                    "FetchInvoice",
                    Parameters: new[] { new ParameterDescriptor("id", new PublicTypeDescriptor("string")) },
                    Output: new OutputDescriptor("invoice", new PublicTypeDescriptor("service/Billing/Invoice"))),
                new ActionDescriptor(
                    "ApproveInvoice",
                    Parameters: Array.Empty<ParameterDescriptor>(),
                    Output: null)
            }));

        return registry;
    }

    [Fact]
    public void ValidateGraph_WithValidConditionAndLoopCollectionExpressions_Succeeds()
    {
        var registry = CreateBillingTypeRegistry();

        var graph = new AutomationGraphDocument
        {
            Id = "valid_expr_graph",
            FormatVersion = "0.1",
            EntrypointNodeId = "fetch_invoice",
            Nodes = new[]
            {
                new AutomationGraphNode
                {
                    Id = "fetch_invoice",
                    Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference("BillingService", "FetchInvoice")
                },
                new AutomationGraphNode
                {
                    Id = "check_total",
                    Kind = GraphNodeKinds.Condition,
                    ControlFlow = new GraphControlFlow
                    {
                        Condition = "node.fetch_invoice.invoice.Total >= Threshold && fetch_invoice.invoice.IsApproved",
                        ThenNodeId = "loop_invoices",
                        ElseNodeId = "done"
                    }
                },
                new AutomationGraphNode
                {
                    Id = "loop_invoices",
                    Kind = GraphNodeKinds.Loop,
                    ControlFlow = new GraphControlFlow
                    {
                        LoopKind = "forEach",
                        Collection = "InvoiceList",
                        ItemVariable = "currentInv",
                        BodyNodeId = "approve_step",
                        CompletedNodeId = "done"
                    }
                },
                new AutomationGraphNode
                {
                    Id = "approve_step",
                    Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference("BillingService", "ApproveInvoice")
                },
                new AutomationGraphNode
                {
                    Id = "done",
                    Kind = GraphNodeKinds.Return
                }
            },
            Edges = new[]
            {
                new GraphEdge("fetch_invoice", "check_total"),
                new GraphEdge("check_total", "loop_invoices", GraphPortNames.Then),
                new GraphEdge("check_total", "done", GraphPortNames.Else),
                new GraphEdge("loop_invoices", "approve_step", GraphPortNames.Body),
                new GraphEdge("loop_invoices", "done", GraphPortNames.Completed)
            }
        };

        var result = _validator.Validate(graph, new GraphValidationOptions
        {
            TypeRegistry = registry,
            RequireRegisteredServiceMetadata = true,
            RequireRegisteredCustomTypes = true
        });

        Assert.True(result.IsValid, string.Join("; ", result.Diagnostics));
    }

    [Fact]
    public void ValidateGraph_WithSyntaxErrorInCondition_ReportsExpressionSyntaxDiagnostic()
    {
        var graph = new AutomationGraphDocument
        {
            Id = "bad_syntax_graph",
            FormatVersion = "0.1",
            Nodes = new[]
            {
                new AutomationGraphNode
                {
                    Id = "cond_1",
                    Kind = GraphNodeKinds.Condition,
                    ControlFlow = new GraphControlFlow
                    {
                        Condition = "total >= * 100",
                        ThenNodeId = "done"
                    }
                },
                new AutomationGraphNode
                {
                    Id = "done",
                    Kind = GraphNodeKinds.Return
                }
            }
        };

        var result = _validator.Validate(graph);
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == ExpressionDiagnosticCodes.UnexpectedExpressionToken && e.Path == "cond_1");
    }

    [Fact]
    public void ValidateGraph_WithNonBooleanCondition_ReportsUnsupportedExpressionConversion()
    {
        var registry = CreateBillingTypeRegistry();

        var graph = new AutomationGraphDocument
        {
            Id = "non_bool_cond_graph",
            FormatVersion = "0.1",
            Nodes = new[]
            {
                new AutomationGraphNode
                {
                    Id = "cond_non_bool",
                    Kind = GraphNodeKinds.Condition,
                    ControlFlow = new GraphControlFlow
                    {
                        Condition = "Threshold + 10.0", // double, not bool
                        ThenNodeId = "done"
                    }
                },
                new AutomationGraphNode
                {
                    Id = "done",
                    Kind = GraphNodeKinds.Return
                }
            }
        };

        var result = _validator.Validate(graph, new GraphValidationOptions { TypeRegistry = registry });
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == ExpressionDiagnosticCodes.UnsupportedExpressionConversion && e.Path == "cond_non_bool");
    }

    [Fact]
    public void ValidateGraph_WithNullableConditionAndInvalidLoopCollection_ReportsExpectedDiagnostics()
    {
        var registry = CreateBillingTypeRegistry();

        var graph = new AutomationGraphDocument
        {
            Id = "invalid_loop_and_cond",
            FormatVersion = "0.1",
            Nodes = new[]
            {
                new AutomationGraphNode
                {
                    Id = "cond_nullable",
                    Kind = GraphNodeKinds.Condition,
                    ControlFlow = new GraphControlFlow
                    {
                        Condition = "NullableFlag", // bool?, not bool
                        ThenNodeId = "loop_non_coll"
                    }
                },
                new AutomationGraphNode
                {
                    Id = "loop_non_coll",
                    Kind = GraphNodeKinds.Loop,
                    ControlFlow = new GraphControlFlow
                    {
                        LoopKind = "forEach",
                        Collection = "Threshold", // double, not collection
                        BodyNodeId = "done"
                    }
                },
                new AutomationGraphNode
                {
                    Id = "loop_nullable_coll",
                    Kind = GraphNodeKinds.Loop,
                    ControlFlow = new GraphControlFlow
                    {
                        LoopKind = "forEach",
                        Collection = "NullableInvoiceList", // string[]?, nullable collection
                        BodyNodeId = "done"
                    }
                },
                new AutomationGraphNode
                {
                    Id = "done",
                    Kind = GraphNodeKinds.Return
                }
            }
        };

        var result = _validator.Validate(graph, new GraphValidationOptions { TypeRegistry = registry });
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == ExpressionDiagnosticCodes.IncompatibleExpressionNullability && e.Path == "cond_nullable");
        Assert.Contains(result.Errors, e => e.Code == ExpressionDiagnosticCodes.UnsupportedExpressionConversion && e.Path == "loop_non_coll");
        Assert.Contains(result.Errors, e => e.Code == ExpressionDiagnosticCodes.IncompatibleExpressionNullability && e.Path == "loop_nullable_coll");
    }

    [Fact]
    public void ValidateGraph_WithUnknownNodeOrUnknownPropertyInCondition_ReportsExpressionDiagnostics()
    {
        var registry = CreateBillingTypeRegistry();

        var graph = new AutomationGraphDocument
        {
            Id = "unknown_refs_graph",
            FormatVersion = "0.1",
            Nodes = new[]
            {
                new AutomationGraphNode
                {
                    Id = "fetch_invoice",
                    Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference("BillingService", "FetchInvoice")
                },
                new AutomationGraphNode
                {
                    Id = "cond_unknown_node",
                    Kind = GraphNodeKinds.Condition,
                    ControlFlow = new GraphControlFlow
                    {
                        Condition = "node.missing_step.invoice.Total > 0",
                        ThenNodeId = "done"
                    }
                },
                new AutomationGraphNode
                {
                    Id = "cond_unknown_prop",
                    Kind = GraphNodeKinds.Condition,
                    ControlFlow = new GraphControlFlow
                    {
                        Condition = "node.fetch_invoice.invoice.NonExistentField == 1",
                        ThenNodeId = "done"
                    }
                },
                new AutomationGraphNode
                {
                    Id = "done",
                    Kind = GraphNodeKinds.Return
                }
            }
        };

        var result = _validator.Validate(graph, new GraphValidationOptions { TypeRegistry = registry });
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == ExpressionDiagnosticCodes.UnknownNodeReference && e.Path == "cond_unknown_node");
        Assert.Contains(result.Errors, e => e.Code == ExpressionDiagnosticCodes.UnknownPropertyReference && e.Path == "cond_unknown_prop");
    }
}

