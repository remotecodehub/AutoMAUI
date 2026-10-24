using AutoPackages.Abstractions.Metadata;
using Xunit;

namespace AutoSerialization.Tests;

public class TypeSystemGraphIntegrationTests
{
    private readonly AutomationGraphValidator _validator = new();

    [Fact]
    public void ValidateGraph_CompatibleActionToActionConnection_ViaServiceMetadata_Succeeds()
    {
        var registry = CreateSampleRegistry();

        var graph = new AutomationGraphDocument
        {
            Id = "workflow-valid",
            Nodes =
            [
                new AutomationGraphNode
                {
                    Id = "fetchUser",
                    Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference
                    {
                        ServiceId = "Acme.Users",
                        ActionId = "getUserEmail"
                    }
                },
                new AutomationGraphNode
                {
                    Id = "sendMail",
                    Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference
                    {
                        ServiceId = "Acme.Mail",
                        ActionId = "sendEmail"
                    }
                }
            ],
            Edges =
            [
                new GraphEdge
                {
                    SourceNodeId = "fetchUser",
                    SourcePort = "output",
                    TargetNodeId = "sendMail",
                    TargetPort = "recipient"
                }
            ]
        };

        var result = _validator.Validate(graph, new GraphValidationOptions
        {
            TypeRegistry = registry,
            RequireRegisteredServiceMetadata = true,
            RequireRegisteredCustomTypes = true
        });

        Assert.True(result.IsValid, string.Join("; ", result.Diagnostics.Select(d => $"{d.Code}: {d.Message}")));
    }

    [Fact]
    public void ValidateGraph_IncompatibleActionToActionConnection_ReportsIncompatibleType()
    {
        var registry = CreateSampleRegistry();

        var graph = new AutomationGraphDocument
        {
            Id = "workflow-incompatible",
            Nodes =
            [
                new AutomationGraphNode
                {
                    Id = "countUsers",
                    Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference
                    {
                        ServiceId = "Acme.Users",
                        ActionId = "countActiveUsers" // returns int
                    }
                },
                new AutomationGraphNode
                {
                    Id = "setFlag",
                    Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference
                    {
                        ServiceId = "Acme.Users",
                        ActionId = "setMaintenanceMode" // expects bool
                    }
                }
            ],
            Edges =
            [
                new GraphEdge
                {
                    SourceNodeId = "countUsers",
                    SourcePort = "output",
                    TargetNodeId = "setFlag",
                    TargetPort = "enabled"
                }
            ]
        };

        var result = _validator.Validate(graph, new GraphValidationOptions
        {
            TypeRegistry = registry,
            RequireRegisteredServiceMetadata = true
        });

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == TypeDiagnosticCodes.IncompatibleType);
    }

    [Fact]
    public void ValidateGraph_NullableOutputToNonNullableInput_ReportsIncompatibleNullability()
    {
        var graph = new AutomationGraphDocument
        {
            Id = "nullable-mismatch",
            Nodes =
            [
                new AutomationGraphNode
                {
                    Id = "readOptionalVar",
                    Kind = GraphNodeKinds.VariableRead,
                    Variable = new GraphVariableReference
                    {
                        VariableName = "optionalToken",
                        TypeHint = "string?"
                    }
                },
                new AutomationGraphNode
                {
                    Id = "requireNonNullString",
                    Kind = GraphNodeKinds.VariableWrite,
                    Variable = new GraphVariableReference
                    {
                        VariableName = "requiredToken",
                        TypeHint = "string"
                    }
                }
            ],
            Edges =
            [
                new GraphEdge
                {
                    SourceNodeId = "readOptionalVar",
                    SourcePort = "value",
                    TargetNodeId = "requireNonNullString",
                    TargetPort = "value"
                }
            ]
        };

        var result = _validator.Validate(graph);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == TypeDiagnosticCodes.IncompatibleNullability);
    }

    [Fact]
    public void ValidateGraph_CollectionIncompatibility_ReportsIncompatibleCollectionType()
    {
        var graph = new AutomationGraphDocument
        {
            Id = "collection-mismatch",
            Nodes =
            [
                new AutomationGraphNode
                {
                    Id = "produceStrings",
                    Kind = GraphNodeKinds.VariableRead,
                    Variable = new GraphVariableReference
                    {
                        VariableName = "names",
                        TypeHint = "string[]"
                    }
                },
                new AutomationGraphNode
                {
                    Id = "consumeInts",
                    Kind = GraphNodeKinds.VariableWrite,
                    Variable = new GraphVariableReference
                    {
                        VariableName = "ids",
                        TypeHint = "int[]"
                    }
                }
            ],
            Edges =
            [
                new GraphEdge
                {
                    SourceNodeId = "produceStrings",
                    SourcePort = "value",
                    TargetNodeId = "consumeInts",
                    TargetPort = "value"
                }
            ]
        };

        var result = _validator.Validate(graph);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == TypeDiagnosticCodes.IncompatibleCollectionType);
    }

    [Fact]
    public void ValidateGraph_CustomPluginTypes_ValidAndInvalidScenarios()
    {
        var registry = new AutomationTypeRegistry();
        registry.RegisterStructuredType(new StructuredTypeDescriptor
        {
            TypeId = "service/Acme.Orders/OrderSummary",
            ServiceId = "Acme.Orders",
            TypeName = "OrderSummary",
            SchemaVersion = "1.1",
            Properties =
            [
                new StructuredTypePropertyDescriptor
                {
                    Name = "orderId",
                    Type = AutomationTypeDescriptor.String,
                    IsRequired = true
                }
            ]
        });

        // 1. Valid custom type flow (v1.1 -> v1.0 is backward-compatible)
        var validGraph = new AutomationGraphDocument
        {
            Id = "custom-type-valid",
            Nodes =
            [
                new AutomationGraphNode
                {
                    Id = "produceOrder",
                    Kind = GraphNodeKinds.Property,
                    Property = new GraphPropertyReference
                    {
                        PropertyId = "currentOrder",
                        TypeHint = "service/Acme.Orders/OrderSummary@1.1"
                    }
                },
                new AutomationGraphNode
                {
                    Id = "storeOrder",
                    Kind = GraphNodeKinds.VariableWrite,
                    Variable = new GraphVariableReference
                    {
                        VariableName = "savedOrder",
                        TypeHint = "service/Acme.Orders/OrderSummary@1.0?"
                    }
                }
            ],
            Edges =
            [
                new GraphEdge
                {
                    SourceNodeId = "produceOrder",
                    TargetNodeId = "storeOrder"
                }
            ]
        };

        var validResult = _validator.Validate(validGraph, new GraphValidationOptions
        {
            TypeRegistry = registry,
            RequireRegisteredCustomTypes = true
        });
        Assert.True(validResult.IsValid, string.Join("; ", validResult.Diagnostics.Select(d => $"{d.Code}: {d.Message}")));

        // 2. Unregistered plugin type when RequireRegisteredCustomTypes is true -> TYP009 UnknownPluginType
        var unregisteredGraph = new AutomationGraphDocument
        {
            Id = "custom-type-unregistered",
            Nodes =
            [
                new AutomationGraphNode
                {
                    Id = "unknownPluginNode",
                    Kind = GraphNodeKinds.Property,
                    Property = new GraphPropertyReference
                    {
                        PropertyId = "missingDto",
                        TypeHint = "service/Acme.Unknown/MissingDto@1.0"
                    }
                }
            ]
        };

        var unregisteredResult = _validator.Validate(unregisteredGraph, new GraphValidationOptions
        {
            TypeRegistry = registry,
            RequireRegisteredCustomTypes = true
        });
        Assert.False(unregisteredResult.IsValid);
        Assert.Contains(unregisteredResult.Diagnostics, d => d.Code == TypeDiagnosticCodes.UnknownPluginType);

        // 3. Incompatible custom types (OrderSummary -> Invoice) -> TYP008 IncompatibleCustomType
        var incompatibleCustomGraph = new AutomationGraphDocument
        {
            Id = "custom-type-mismatch",
            Nodes =
            [
                new AutomationGraphNode
                {
                    Id = "nodeOrder",
                    Kind = GraphNodeKinds.Property,
                    Property = new GraphPropertyReference
                    {
                        PropertyId = "order",
                        TypeHint = "service/Acme.Orders/OrderSummary@1.1"
                    }
                },
                new AutomationGraphNode
                {
                    Id = "nodeInvoice",
                    Kind = GraphNodeKinds.VariableWrite,
                    Variable = new GraphVariableReference
                    {
                        VariableName = "invoice",
                        TypeHint = "service/Acme.Orders/Invoice@1.0"
                    }
                }
            ],
            Edges =
            [
                new GraphEdge
                {
                    SourceNodeId = "nodeOrder",
                    TargetNodeId = "nodeInvoice"
                }
            ]
        };

        var incompatibleCustomResult = _validator.Validate(incompatibleCustomGraph);
        Assert.False(incompatibleCustomResult.IsValid);
        Assert.Contains(incompatibleCustomResult.Diagnostics, d => d.Code == TypeDiagnosticCodes.IncompatibleCustomType);
    }

    [Fact]
    public void ValidateGraph_MissingServiceMetadata_AndInvalidPorts_ReportExpectedDiagnostics()
    {
        var registry = CreateSampleRegistry();

        var graph = new AutomationGraphDocument
        {
            Id = "missing-metadata-graph",
            Nodes =
            [
                new AutomationGraphNode
                {
                    Id = "missingServiceAction",
                    Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference
                    {
                        ServiceId = "Acme.NonExistent",
                        ActionId = "run"
                    }
                },
                new AutomationGraphNode
                {
                    Id = "missingActionOnKnownService",
                    Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference
                    {
                        ServiceId = "Acme.Users",
                        ActionId = "nonExistentAction"
                    }
                },
                new AutomationGraphNode
                {
                    Id = "explicitPortsNode",
                    Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference
                    {
                        ServiceId = "Acme.Users",
                        ActionId = "getUserEmail"
                    },
                    Inputs = new Dictionary<string, AutomationTypeDescriptor>
                    {
                        ["userId"] = AutomationTypeDescriptor.String
                    },
                    Outputs = new Dictionary<string, AutomationTypeDescriptor>
                    {
                        ["email"] = AutomationTypeDescriptor.String
                    }
                }
            ],
            Edges =
            [
                new GraphEdge
                {
                    SourceNodeId = "explicitPortsNode",
                    SourcePort = "nonExistentOutputPort",
                    TargetNodeId = "missingServiceAction",
                    TargetPort = "input"
                }
            ]
        };

        var result = _validator.Validate(graph, new GraphValidationOptions
        {
            TypeRegistry = registry,
            RequireRegisteredServiceMetadata = true
        });

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == TypeDiagnosticCodes.MissingTypeMetadata);
        Assert.Contains(result.Diagnostics, d => d.Code == TypeDiagnosticCodes.InvalidPortTypeBinding);
    }

    [Fact]
    public void TypedGraphDocument_SerializesAndDeserializesRoundTrip_AndValidatesFromJson()
    {
        var graph = new AutomationGraphDocument
        {
            Id = "typed-graph-roundtrip",
            Nodes =
            [
                new AutomationGraphNode
                {
                    Id = "produceCount",
                    Kind = GraphNodeKinds.Property,
                    Property = new GraphPropertyReference
                    {
                        PropertyId = "retryCount",
                        TypeHint = "int"
                    },
                    OutputType = AutomationTypeDescriptor.Integer
                },
                new AutomationGraphNode
                {
                    Id = "consumeLong",
                    Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference
                    {
                        ServiceId = "Acme.Metrics",
                        ActionId = "recordMetric"
                    },
                    Inputs = new Dictionary<string, AutomationTypeDescriptor>
                    {
                        ["metricValue"] = AutomationTypeDescriptor.Long
                    },
                    Outputs = new Dictionary<string, AutomationTypeDescriptor>
                    {
                        ["accepted"] = AutomationTypeDescriptor.Boolean
                    }
                }
            ],
            Edges =
            [
                new GraphEdge
                {
                    SourceNodeId = "produceCount",
                    SourcePort = "output",
                    TargetNodeId = "consumeLong",
                    TargetPort = "metricValue"
                }
            ]
        };

        string json = AutomationGraphSerializer.Serialize(graph);
        var restored = AutomationGraphSerializer.Deserialize(json);

        Assert.Equal(AutomationTypeDescriptor.Integer, restored.Nodes[0].OutputType);
        Assert.Equal(AutomationTypeDescriptor.Long, restored.Nodes[1].Inputs!["metricValue"]);
        Assert.Equal(AutomationTypeDescriptor.Boolean, restored.Nodes[1].Outputs!["accepted"]);

        var validationResult = _validator.Validate(json);
        Assert.True(validationResult.IsValid);
    }

    [Fact]
    public void ValidateGraph_PropertyAndVariableTypeHints_AndVoidPortErrors_AreValidated()
    {
        var registry = CreateSampleRegistry();
        registry.RegisterVariable("declaredCount", AutomationTypeDescriptor.Integer);

        var graph = new AutomationGraphDocument
        {
            Id = "property-variable-typehints",
            Nodes =
            [
                new AutomationGraphNode
                {
                    Id = "propVoidError",
                    Kind = GraphNodeKinds.Property,
                    Property = new GraphPropertyReference
                    {
                        ServiceId = "Acme.Users",
                        PropertyId = "defaultDomain",
                        TypeHint = "void"
                    }
                },
                new AutomationGraphNode
                {
                    Id = "propMismatchWithService",
                    Kind = GraphNodeKinds.Property,
                    Property = new GraphPropertyReference
                    {
                        ServiceId = "Acme.Users",
                        PropertyId = "defaultDomain", // service property is string
                        TypeHint = "bool"
                    }
                },
                new AutomationGraphNode
                {
                    Id = "varVoidError",
                    Kind = GraphNodeKinds.VariableRead,
                    Variable = new GraphVariableReference
                    {
                        VariableName = "declaredCount",
                        TypeHint = "void"
                    }
                },
                new AutomationGraphNode
                {
                    Id = "varMismatchWithRegistry",
                    Kind = GraphNodeKinds.VariableWrite,
                    Variable = new GraphVariableReference
                    {
                        VariableName = "declaredCount", // int
                        TypeHint = "bool"
                    },
                    Inputs = new Dictionary<string, AutomationTypeDescriptor>
                    {
                        ["voidInput"] = AutomationTypeDescriptor.Void
                    }
                }
            ]
        };

        var result = _validator.Validate(graph, new GraphValidationOptions
        {
            TypeRegistry = registry,
            RequireRegisteredServiceMetadata = true
        });

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == TypeDiagnosticCodes.InvalidTypeMetadata);
        Assert.Contains(result.Diagnostics, d => d.Code == TypeDiagnosticCodes.IncompatibleType);
        Assert.Contains(result.Diagnostics, d => d.Code == TypeDiagnosticCodes.InvalidPortTypeBinding);
    }

    private static AutomationTypeRegistry CreateSampleRegistry()
    {
        var registry = new AutomationTypeRegistry();

        registry.RegisterService(new ServiceDescriptor(
            Id: "Acme.Users",
            DisplayName: "Users Service",
            Description: null,
            Version: "1.0.0",
            Capabilities: [new CapabilityDescriptor("users", "Users")],
            Properties:
            [
                new PropertyDescriptor("defaultDomain", new PublicTypeDescriptor("string"), "Default Domain")
            ],
            Actions:
            [
                new ActionDescriptor(
                    Id: "getUserEmail",
                    DisplayName: "Get User Email",
                    Description: null,
                    Parameters: [new ParameterDescriptor("userId", new PublicTypeDescriptor("string"), "User ID")],
                    Output: new OutputDescriptor("email", new PublicTypeDescriptor("string"), "Email")),
                new ActionDescriptor(
                    Id: "countActiveUsers",
                    DisplayName: "Count Active Users",
                    Description: null,
                    Parameters: [],
                    Output: new OutputDescriptor("count", new PublicTypeDescriptor("int"), "Count")),
                new ActionDescriptor(
                    Id: "setMaintenanceMode",
                    DisplayName: "Set Maintenance Mode",
                    Description: null,
                    Parameters: [new ParameterDescriptor("enabled", new PublicTypeDescriptor("bool"), "Enabled")],
                    Output: null)
            ]));

        registry.RegisterService(new ServiceDescriptor(
            Id: "Acme.Mail",
            DisplayName: "Mail Service",
            Description: null,
            Version: "1.0.0",
            Capabilities: [new CapabilityDescriptor("mail", "Mail")],
            Properties: [],
            Actions:
            [
                new ActionDescriptor(
                    Id: "sendEmail",
                    DisplayName: "Send Email",
                    Description: null,
                    Parameters:
                    [
                        new ParameterDescriptor("recipient", new PublicTypeDescriptor("string"), "Recipient"),
                        new ParameterDescriptor("subject", new PublicTypeDescriptor("string", isNullable: true), "Subject")
                    ],
                    Output: new OutputDescriptor("sent", new PublicTypeDescriptor("bool"), "Sent"))
            ]));

        return registry;
    }
}
