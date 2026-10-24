using AutoCore;
using AutoPackages.Abstractions.Metadata;
using Xunit;

namespace AutoSerialization.Tests;

public class TypeSystemSecurityAndIsolationTests
{
    [Fact]
    public void TypeSystemAssemblies_HaveNoUiOrRuntimeDependencies()
    {
        var serializationAssembly = typeof(AutomationTypeDescriptor).Assembly;
        var coreAssembly = typeof(DiagnosticCodes).Assembly;
        var abstractionsAssembly = typeof(PublicTypeDescriptor).Assembly;

        var referencedNames = serializationAssembly.GetReferencedAssemblies()
            .Concat(coreAssembly.GetReferencedAssemblies())
            .Concat(abstractionsAssembly.GetReferencedAssemblies())
            .Select(a => a.Name ?? string.Empty)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        string[] forbiddenDependencies =
        [
            "Microsoft.Maui",
            "Microsoft.AspNetCore.Components",
            "MudBlazor",
            "Cytoscape",
            "NuGet.Protocol",
            "NuGet.Packaging",
            "Microsoft.CodeAnalysis.CSharp.Scripting"
        ];

        foreach (var forbidden in forbiddenDependencies)
        {
            Assert.DoesNotContain(
                referencedNames,
                r => r.StartsWith(forbidden, StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public void TypeValidation_NeverLoadsNewAssemblies_AndNeverExecutesPluginCode()
    {
        static string[] GetNonFrameworkAssemblies() =>
            AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetName().Name ?? string.Empty)
                .Where(n => !n.StartsWith("System", StringComparison.OrdinalIgnoreCase) &&
                            !n.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase) &&
                            !n.StartsWith("netstandard", StringComparison.OrdinalIgnoreCase) &&
                            !n.StartsWith("xunit", StringComparison.OrdinalIgnoreCase))
                .OrderBy(n => n, StringComparer.Ordinal)
                .ToArray();

        var loadedBefore = GetNonFrameworkAssemblies();

        var registry = new AutomationTypeRegistry();
        registry.RegisterStructuredType(new StructuredTypeDescriptor
        {
            TypeId = "service/Untrusted.Plugin/Payload",
            ServiceId = "Untrusted.Plugin",
            TypeName = "Payload",
            SchemaVersion = "1.0",
            Properties =
            [
                new StructuredTypePropertyDescriptor
                {
                    Name = "data",
                    Type = AutomationTypeDescriptor.Binary,
                    IsRequired = true
                }
            ]
        });

        var graph = new AutomationGraphDocument
        {
            Id = "isolation-verification",
            Nodes =
            [
                new AutomationGraphNode
                {
                    Id = "nodeA",
                    Kind = GraphNodeKinds.Property,
                    Property = new GraphPropertyReference
                    {
                        PropertyId = "payload",
                        TypeHint = "service/Untrusted.Plugin/Payload@1.0"
                    }
                },
                new AutomationGraphNode
                {
                    Id = "nodeB",
                    Kind = GraphNodeKinds.VariableWrite,
                    Variable = new GraphVariableReference
                    {
                        VariableName = "storedPayload",
                        TypeHint = "object"
                    }
                }
            ],
            Edges =
            [
                new GraphEdge
                {
                    SourceNodeId = "nodeA",
                    TargetNodeId = "nodeB"
                }
            ]
        };

        var validator = new AutomationGraphValidator();
        var result = validator.Validate(graph, new GraphValidationOptions
        {
            TypeRegistry = registry,
            RequireRegisteredCustomTypes = true
        });

        Assert.True(result.IsValid);

        var loadedAfter = GetNonFrameworkAssemblies();

        Assert.Equal(loadedBefore, loadedAfter);
        Assert.DoesNotContain(loadedAfter, n => n.Contains("Untrusted", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void GraphTypeValidation_RejectsClrAssemblyQualifiedTypeHints_AndRejectsSecretValues()
    {
        string graphJsonWithClrTypeAndSecret = """
        {
          "formatVersion": "0.1",
          "id": "security-check-graph",
          "nodes": [
            {
              "id": "maliciousNode",
              "kind": "property",
              "password": "plain-text-secret-not-allowed",
              "property": {
                "propertyId": "prop1",
                "typeHint": "EvilNamespace.Exploit, EvilAssembly, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null"
              }
            }
          ]
        }
        """;

        var validator = new AutomationGraphValidator();
        var result = validator.Validate(graphJsonWithClrTypeAndSecret);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == DiagnosticCodes.SecretValueNotAllowed);
        Assert.Contains(result.Diagnostics, d => d.Code == TypeDiagnosticCodes.InvalidTypeIdentifier);
    }
}
