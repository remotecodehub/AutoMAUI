using System.IO.Compression;
using System.Text;
using System.Text.Json;
using AutoCore;
using AutoPackages.Abstractions.Metadata;
using Xunit;

namespace AutoSerialization.Tests;

public class AutoSerializationComprehensiveBranchTests
{
    [Fact]
    public void AutomationManifestSchema_And_AutomationManifestSerializer_CoverAllBranches()
    {
        string schema1 = AutomationManifestSchema.GetSchemaJson();
        string schema2 = AutomationManifestSchema.GetSchemaJson();
        Assert.False(string.IsNullOrWhiteSpace(schema1));
        Assert.Same(schema1, schema2);

        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "test-auto",
            Name = "Test Automation",
            Version = "1.0.0",
            Entrypoint = new AutomationEntrypoint
            {
                Kind = "graph",
                Path = "automation/graphs/main.json",
                Id = "ep-1",
                Description = "Main entrypoint"
            },
            Dependencies = new[]
            {
                new AutomationDependency { Id = "My.Service", Version = "1.0.0", Source = "https://feed", Description = "Dep desc" }
            },
            Variables = new[]
            {
                new AutomationVariableDeclaration { Name = "v1", Type = "string", DefaultValue = "hello", Description = "Var desc", Required = true }
            },
            Secrets = new[]
            {
                new AutomationSecretDeclaration { Name = "s1", Description = "Sec desc", Reference = "ENV_SEC", Required = true }
            },
            Environment = new[]
            {
                new AutomationEnvironmentVariableDeclaration { Name = "ENV_1", DefaultValue = "val", Description = "Env desc", Required = true }
            },
            Assets = new[]
            {
                new AutomationAssetDeclaration { Name = "a1", Path = "assets/data.txt", ContentType = "text/plain", Description = "Asset desc" }
            }
        };

        string compactJson = AutomationManifestSerializer.Serialize(manifest, indented: false);
        Assert.False(string.IsNullOrWhiteSpace(compactJson));

        using var memStream = new MemoryStream();
        AutomationManifestSerializer.Serialize(memStream, manifest, indented: false);
        memStream.Position = 0;

        var fromStream = AutomationManifestSerializer.Deserialize(memStream);
        Assert.Equal("test-auto", fromStream.Id);

        memStream.Position = 0;
        Assert.True(AutomationManifestSerializer.TryDeserialize(memStream, out var tryManifest, out var tryDiags));
        Assert.NotNull(tryManifest);
        Assert.True(tryDiags.IsValid);

        Assert.False(AutomationManifestSerializer.TryDeserialize("", out _, out var emptyDiags));
        Assert.False(emptyDiags.IsValid);

        Assert.False(AutomationManifestSerializer.TryDeserialize("[1, 2, 3]", out _, out var arrayDiags));
        Assert.False(arrayDiags.IsValid);

        Assert.False(AutomationManifestSerializer.TryDeserialize("{bad json", out _, out var badDiags));
        Assert.False(badDiags.IsValid);

        Assert.False(AutomationManifestSerializer.TryDeserialize((Stream)null!, out _, out _));
        using var zeroStream = new MemoryStream();
        Assert.False(AutomationManifestSerializer.TryDeserialize(zeroStream, out _, out _));
    }

    [Fact]
    public void AutomationManifestConverters_CoverShorthandObjectAndArrayFormsAndErrorPaths()
    {
        // Shorthand entrypoint strings (.json under scripts/, .csx, .py, .sh, .ps1, .json under graphs/)
        string[] entrypointPaths =
        {
            "automation/scripts/s.json",
            "scripts/s.json",
            "nested/scripts/s.json",
            "automation/graphs/g.json",
            "run.csx",
            "run.cs",
            "run.py",
            "run.sh",
            "run.ps1",
            "custom.bin"
        };

        foreach (var path in entrypointPaths)
        {
            string json = $$"""
            {
              "formatVersion": "0.1",
              "id": "ep-test",
              "name": "EP Test",
              "version": "1.0.0",
              "entrypoint": "{{path}}"
            }
            """;
            var parsed = AutomationManifestSerializer.Deserialize(json);
            Assert.NotNull(parsed.Entrypoint);
            Assert.Equal(path, parsed.Entrypoint!.Path);
        }

        // Object map form for dependencies, variables, secrets, environment, assets + single string tags
        const string objectMapManifestJson = """
        {
          "formatVersion": "0.1",
          "id": "map-test",
          "name": "Map Test",
          "version": "1.0.0",
          "tags": "single-tag",
          "entrypoint": null,
          "dependencies": {
            "Simple.Dep": "1.0.0",
            "Detailed.Dep": {
              "version": "2.0.0",
              "source": "https://api.nuget.org/v3/index.json",
              "description": "Detailed"
            }
          },
          "variables": {
            "strVar": "abc",
            "intVar": 42,
            "dblVar": 3.14,
            "boolTrue": true,
            "boolFalse": false,
            "nullVar": null,
            "arrVar": [1, 2],
            "objVar": {
              "type": "int",
              "defaultValue": 99,
              "description": "Obj var",
              "required": true
            }
          },
          "secrets": {
            "sec1": {
              "description": "Secret 1",
              "reference": "SEC_1",
              "required": false
            }
          },
          "environment": {
            "ENV_STR": "default_str",
            "ENV_OBJ": {
              "description": "Env obj",
              "defaultValue": "def_obj",
              "required": true
            }
          },
          "assets": {
            "assetStr": "assets/simple.txt",
            "assetObj": {
              "path": "assets/complex.json",
              "description": "Complex asset",
              "contentType": "application/json"
            }
          }
        }
        """;

        var mapManifest = AutomationManifestSerializer.Deserialize(objectMapManifestJson);
        Assert.Single(mapManifest.Tags!);
        Assert.Equal(2, mapManifest.Dependencies!.Count);
        Assert.Equal(8, mapManifest.Variables!.Count);
        Assert.Single(mapManifest.Secrets!);
        Assert.Equal(2, mapManifest.Environment!.Count);
        Assert.Equal(2, mapManifest.Assets!.Count);

        // Null collections and direct converter Read/Write coverage
        const string nullCollectionsJson = """
        {
          "formatVersion": "0.1",
          "id": "null-test",
          "name": "Null Test",
          "version": "1.0.0",
          "tags": ["t1", "t2"],
          "dependencies": [{"id": "D1", "version": "1.0.0"}],
          "variables": [{"name": "v1", "type": "string", "required": true}],
          "secrets": [{"name": "s1", "required": false}],
          "environment": [{"name": "E1", "required": false}],
          "assets": [{"name": "a1", "path": "assets/a.txt"}]
        }
        """;
        var arrayManifest = AutomationManifestSerializer.Deserialize(nullCollectionsJson);
        Assert.Equal(2, arrayManifest.Tags.Count);
        Assert.Single(arrayManifest.Dependencies);
        Assert.Single(arrayManifest.Variables);
        Assert.Single(arrayManifest.Secrets);
        Assert.Single(arrayManifest.Environment);
        Assert.Single(arrayManifest.Assets);

        // Error branches in converters
        Assert.Throws<JsonException>(() => AutomationManifestSerializer.Deserialize("""{"entrypoint": 123}"""));
        Assert.Throws<JsonException>(() => AutomationManifestSerializer.Deserialize("""{"tags": 123}"""));
        Assert.Throws<JsonException>(() => AutomationManifestSerializer.Deserialize("""{"dependencies": 123}"""));
        Assert.Throws<JsonException>(() => AutomationManifestSerializer.Deserialize("""{"dependencies": [123]}"""));
        Assert.Throws<JsonException>(() => AutomationManifestSerializer.Deserialize("""{"dependencies": {"A": 123}}"""));
        Assert.Throws<JsonException>(() => AutomationManifestSerializer.Deserialize("""{"variables": 123}"""));
        Assert.Throws<JsonException>(() => AutomationManifestSerializer.Deserialize("""{"variables": [123]}"""));
        Assert.Throws<JsonException>(() => AutomationManifestSerializer.Deserialize("""{"secrets": 123}"""));
        Assert.Throws<JsonException>(() => AutomationManifestSerializer.Deserialize("""{"secrets": [123]}"""));
        Assert.Throws<JsonException>(() => AutomationManifestSerializer.Deserialize("""{"environment": 123}"""));
        Assert.Throws<JsonException>(() => AutomationManifestSerializer.Deserialize("""{"environment": [123]}"""));
        Assert.Throws<JsonException>(() => AutomationManifestSerializer.Deserialize("""{"assets": 123}"""));
        Assert.Throws<JsonException>(() => AutomationManifestSerializer.Deserialize("""{"assets": [123]}"""));
    }

    [Fact]
    public void AutomationScriptSerializer_And_Converters_CoverAllBranches()
    {
        const string richScriptJson = """
        {
          "id": "script-1",
          "name": "Rich Script",
          "entrypointNodeId": "n1",
          "nodes": [
            {
              "id": "n1",
              "kind": "action",
              "service": "svc/act",
              "parameters": {
                "pNull": null,
                "pStr": "text",
                "pBoolTrue": true,
                "pBoolFalse": false,
                "pLong": 100,
                "pDouble": 12.34,
                "pNodeOut": { "nodeId": "n0", "output": "res" },
                "pNodeAlt": { "node": "n0" },
                "pVar": { "variable": "myVar" },
                "pSec": { "secret": "mySec" },
                "pAsset": { "asset": "myAsset" },
                "pExpr": { "expression": "1 + 1" },
                "pValObj": { "value": { "nested": [true, false, null, 5, 2.5, "s"] } },
                "pRawObj": { "customKey": "customVal" },
                "pArr": [1, "two", true]
              },
              "outputs": [
                "shorthandOut",
                {
                  "name": "fullOut",
                  "type": "string",
                  "assignToVariable": "vOut",
                  "description": "Full output"
                }
              ]
            },
            {
              "id": "n2",
              "kind": "action",
              "service": "svc.dotAct",
              "outputs": null
            },
            {
              "id": "n3",
              "kind": "action",
              "service": "svcOnly"
            },
            {
              "id": "n4",
              "kind": "action",
              "service": {
                "service": "altSvc",
                "action": "altAct",
                "capability": "altCap"
              }
            },
            {
              "id": "n5",
              "kind": "action",
              "service": {
                "serviceId": "idSvc",
                "actionId": "idAct",
                "capabilityId": "idCap"
              }
            }
          ]
        }
        """;

        var script = AutomationScriptSerializer.Deserialize(richScriptJson);
        Assert.Equal("script-1", script.Id);
        Assert.Equal(5, script.Nodes!.Count);

        // Add literal types (int, float, decimal, JsonElement, custom array) for WriteLiteralValue coverage
        var mutableParams = new Dictionary<string, ScriptParameterValue>(script.Nodes[0].Parameters!)
        {
            ["pInt"] = ScriptParameterValue.FromLiteral(7),
            ["pFloat"] = ScriptParameterValue.FromLiteral(1.5f),
            ["pDecimal"] = ScriptParameterValue.FromLiteral(9.99m)
        };
        using var jeDoc = JsonDocument.Parse("{\"je\":1}");
        mutableParams["pJsonElem"] = ScriptParameterValue.FromLiteral(jeDoc.RootElement.Clone());
        mutableParams["pIntArr"] = ScriptParameterValue.FromLiteral(new[] { 1, 2 });

        var updatedNodes = script.Nodes.ToList();
        updatedNodes[0] = script.Nodes[0] with { Parameters = mutableParams };
        script = script with { Nodes = updatedNodes };

        string serialized = AutomationScriptSerializer.Serialize(script, indented: false);
        Assert.False(string.IsNullOrWhiteSpace(serialized));

        using var mem = new MemoryStream();
        AutomationScriptSerializer.Serialize(mem, script, indented: false);
        mem.Position = 0;

        var fromStream = AutomationScriptSerializer.Deserialize(mem);
        Assert.Equal("script-1", fromStream.Id);

        mem.Position = 0;
        Assert.True(AutomationScriptSerializer.TryDeserialize(mem, out var tryScript, out var tryDiags));
        Assert.NotNull(tryScript);
        Assert.True(tryDiags.IsValid);

        Assert.False(AutomationScriptSerializer.TryDeserialize("", out _, out _));
        Assert.False(AutomationScriptSerializer.TryDeserialize("[1, 2]", out _, out _));
        Assert.False(AutomationScriptSerializer.TryDeserialize("{bad", out _, out _));
        Assert.False(AutomationScriptSerializer.TryDeserialize((Stream)null!, out _, out _));
        using var emptyMem = new MemoryStream();
        Assert.False(AutomationScriptSerializer.TryDeserialize(emptyMem, out _, out _));

        // Converter error paths
        Assert.Throws<JsonException>(() => AutomationScriptSerializer.Deserialize("""{"nodes":[{"id":"n","service":123}]}"""));
        Assert.Throws<JsonException>(() => AutomationScriptSerializer.Deserialize("""{"nodes":[{"id":"n","outputs":123}]}"""));
        Assert.Throws<JsonException>(() => AutomationScriptSerializer.Deserialize("""{"nodes":[{"id":"n","outputs":[123]}]}"""));
    }

    [Fact]
    public async Task AutomationPackageService_CoversLoadAndValidateMethodsAndErrorBranches()
    {
        var service = new AutomationPackageService();

        await Assert.ThrowsAsync<ArgumentException>(() => service.LoadScriptFromArchiveAsync("", "scripts/a.json"));
        await Assert.ThrowsAsync<ArgumentException>(() => service.LoadScriptFromArchiveAsync("a.zip", ""));
        await Assert.ThrowsAsync<ArgumentException>(() => service.LoadScriptFromWorkspaceAsync("", "scripts/a.json"));
        await Assert.ThrowsAsync<ArgumentException>(() => service.LoadScriptFromWorkspaceAsync("dir", ""));
        await Assert.ThrowsAsync<ArgumentException>(() => service.LoadGraphFromArchiveAsync("", "graphs/a.json"));
        await Assert.ThrowsAsync<ArgumentException>(() => service.LoadGraphFromArchiveAsync("a.zip", ""));
        await Assert.ThrowsAsync<ArgumentException>(() => service.LoadGraphFromWorkspaceAsync("", "graphs/a.json"));
        await Assert.ThrowsAsync<ArgumentException>(() => service.LoadGraphFromWorkspaceAsync("dir", ""));

        // Invalid relative paths
        var (s1, d1) = await service.LoadScriptFromArchiveAsync("nonexistent.zip", "../bad.json");
        Assert.Null(s1);
        Assert.False(d1.IsValid);

        var (s2, d2) = await service.LoadScriptFromWorkspaceAsync("nonexistent_dir", "../bad.json");
        Assert.Null(s2);
        Assert.False(d2.IsValid);

        var (g1, dg1) = await service.LoadGraphFromArchiveAsync("nonexistent.zip", "../bad.json");
        Assert.Null(g1);
        Assert.False(dg1.IsValid);

        var (g2, dg2) = await service.LoadGraphFromWorkspaceAsync("nonexistent_dir", "../bad.json");
        Assert.Null(g2);
        Assert.False(dg2.IsValid);

        // Non-existent archive/workspace
        var (_, d3) = await service.LoadScriptFromArchiveAsync("nonexistent_file_123.zip", "scripts/main.json");
        Assert.Contains(d3.Errors, e => e.Code == DiagnosticCodes.ArchiveNotFound);

        var (_, d4) = await service.LoadScriptFromWorkspaceAsync(Path.GetTempPath(), "nonexistent_script_123.json");
        Assert.Contains(d4.Errors, e => e.Code == DiagnosticCodes.EntrypointNotFound);

        var (_, dg3) = await service.LoadGraphFromArchiveAsync("nonexistent_file_123.zip", "graphs/main.json");
        Assert.Contains(dg3.Errors, e => e.Code == DiagnosticCodes.ArchiveNotFound);

        var (_, dg4) = await service.LoadGraphFromWorkspaceAsync(Path.GetTempPath(), "nonexistent_graph_123.json");
        Assert.Contains(dg4.Errors, e => e.Code == DiagnosticCodes.EntrypointNotFound);

        // ValidateGraphAsync / ValidateScriptAsync / ValidateManifestAsync
        var manifestVal = await service.ValidateManifestAsync("{}");
        Assert.False(manifestVal.IsValid);

        var scriptVal = await service.ValidateScriptAsync("{}");
        Assert.False(scriptVal.IsValid);

        var graphVal = await service.ValidateGraphAsync("{}");
        Assert.False(graphVal.IsValid);

        // Temp workspace and archive with valid & invalid scripts and graphs for Load*FromArchiveAsync and Load*FromWorkspaceAsync
        string tempWorkspace = Path.Combine(Path.GetTempPath(), $"AutoSvcWs_{Guid.NewGuid():N}");
        string tempZip = Path.Combine(Path.GetTempPath(), $"AutoSvcZip_{Guid.NewGuid():N}.zip");
        try
        {
            Directory.CreateDirectory(Path.Combine(tempWorkspace, "automation", "scripts"));
            Directory.CreateDirectory(Path.Combine(tempWorkspace, "automation", "graphs"));

            await File.WriteAllTextAsync(
                Path.Combine(tempWorkspace, "index.json"),
                """
                {
                  "formatVersion": "0.1",
                  "id": "ws-test",
                  "name": "WS Test",
                  "version": "1.0.0",
                  "entrypoint": "automation/scripts/valid.json",
                  "entrypoints": [
                    { "kind": "script", "path": "automation/scripts/valid.json" },
                    { "kind": "graph", "path": "automation/graphs/valid.json" }
                  ]
                }
                """);
            await File.WriteAllTextAsync(
                Path.Combine(tempWorkspace, "automation", "scripts", "valid.json"),
                """{"formatVersion":"0.1","id":"s1","nodes":[{"id":"n1","kind":"sequence"}]}""");
            await File.WriteAllTextAsync(
                Path.Combine(tempWorkspace, "automation", "scripts", "invalid.json"),
                """{"formatVersion":"0.1","id":"","nodes":[]}""");
            await File.WriteAllTextAsync(
                Path.Combine(tempWorkspace, "automation", "graphs", "valid.json"),
                """{"formatVersion":"0.1","id":"g1","nodes":[{"id":"n1","kind":"sequence"}]}""");
            await File.WriteAllTextAsync(
                Path.Combine(tempWorkspace, "automation", "graphs", "invalid.json"),
                """{"formatVersion":"0.1","id":"","nodes":[]}""");

            await service.BuildFromDirectoryAsync(tempWorkspace, tempZip);

            // Load valid, invalid, and missing entry from archive & workspace
            var (okScriptZip, dOkScriptZip) = await service.LoadScriptFromArchiveAsync(tempZip, "automation/scripts/valid.json");
            Assert.NotNull(okScriptZip);
            Assert.True(dOkScriptZip.IsValid);

            var (badScriptZip, dBadScriptZip) = await service.LoadScriptFromArchiveAsync(tempZip, "automation/scripts/invalid.json");
            Assert.Null(badScriptZip);
            Assert.False(dBadScriptZip.IsValid);

            var (missScriptZip, dMissScriptZip) = await service.LoadScriptFromArchiveAsync(tempZip, "automation/scripts/missing.json");
            Assert.Null(missScriptZip);
            Assert.Contains(dMissScriptZip.Errors, e => e.Code == DiagnosticCodes.EntrypointNotFound);

            var (okScriptWs, dOkScriptWs) = await service.LoadScriptFromWorkspaceAsync(tempWorkspace, "automation/scripts/valid.json");
            Assert.NotNull(okScriptWs);
            Assert.True(dOkScriptWs.IsValid);

            var (badScriptWs, dBadScriptWs) = await service.LoadScriptFromWorkspaceAsync(tempWorkspace, "automation/scripts/invalid.json");
            Assert.Null(badScriptWs);
            Assert.False(dBadScriptWs.IsValid);

            var (okGraphZip, dOkGraphZip) = await service.LoadGraphFromArchiveAsync(tempZip, "automation/graphs/valid.json");
            Assert.NotNull(okGraphZip);
            Assert.True(dOkGraphZip.IsValid);

            var (badGraphZip, dBadGraphZip) = await service.LoadGraphFromArchiveAsync(tempZip, "automation/graphs/invalid.json");
            Assert.Null(badGraphZip);
            Assert.False(dBadGraphZip.IsValid);

            var (missGraphZip, dMissGraphZip) = await service.LoadGraphFromArchiveAsync(tempZip, "automation/graphs/missing.json");
            Assert.Null(missGraphZip);
            Assert.Contains(dMissGraphZip.Errors, e => e.Code == DiagnosticCodes.EntrypointNotFound);

            var (okGraphWs, dOkGraphWs) = await service.LoadGraphFromWorkspaceAsync(tempWorkspace, "automation/graphs/valid.json");
            Assert.NotNull(okGraphWs);
            Assert.True(dOkGraphWs.IsValid);

            var (badGraphWs, dBadGraphWs) = await service.LoadGraphFromWorkspaceAsync(tempWorkspace, "automation/graphs/invalid.json");
            Assert.Null(badGraphWs);
            Assert.False(dBadGraphWs.IsValid);

            var wsVal = await service.ValidateWorkspaceAsync(tempWorkspace);
            Assert.True(wsVal.IsValid);
        }
        finally
        {
            if (Directory.Exists(tempWorkspace)) Directory.Delete(tempWorkspace, recursive: true);
            if (File.Exists(tempZip)) File.Delete(tempZip);
        }
    }

    [Fact]
    public void TypeSystemIdentifiersRegistryAndValidator_CoverAllRemainingBranches()
    {
        // AutomationTypeIdentifiers branches
        Assert.False(AutomationTypeIdentifiers.IsClrAssemblyQualified(null));
        Assert.True(AutomationTypeIdentifiers.IsClrAssemblyQualified("System.Int32"));
        Assert.True(AutomationTypeIdentifiers.IsClrAssemblyQualified("Microsoft.CSharp.RuntimeBinder"));
        Assert.True(AutomationTypeIdentifiers.IsClrAssemblyQualified("List`1"));
        Assert.True(AutomationTypeIdentifiers.IsClrAssemblyQualified("MyType, MyAssembly"));

        Assert.Null(AutomationTypeIdentifiers.TryNormalizeBuiltInIdentifier(null));
        Assert.Equal("int", AutomationTypeIdentifiers.TryNormalizeBuiltInIdentifier("primitive/integer"));
        Assert.Equal("long", AutomationTypeIdentifiers.TryNormalizeBuiltInIdentifier("int64"));
        Assert.Equal("double", AutomationTypeIdentifiers.TryNormalizeBuiltInIdentifier("decimal"));
        Assert.Equal("bool", AutomationTypeIdentifiers.TryNormalizeBuiltInIdentifier("boolean"));
        Assert.Equal("datetime", AutomationTypeIdentifiers.TryNormalizeBuiltInIdentifier("timestamp"));
        Assert.Equal("bytes", AutomationTypeIdentifiers.TryNormalizeBuiltInIdentifier("byte[]"));
        Assert.Equal("object", AutomationTypeIdentifiers.TryNormalizeBuiltInIdentifier("any"));
        Assert.Equal("void", AutomationTypeIdentifiers.TryNormalizeBuiltInIdentifier("void"));
        Assert.Equal("null", AutomationTypeIdentifiers.TryNormalizeBuiltInIdentifier("null"));
        Assert.Null(AutomationTypeIdentifiers.TryNormalizeBuiltInIdentifier("not-a-builtin"));

        Assert.False(AutomationTypeIdentifiers.TryParseStructuredIdentifier(null, out _, out _));
        Assert.False(AutomationTypeIdentifiers.TryParseStructuredIdentifier("System.String", out _, out _));
        Assert.False(AutomationTypeIdentifiers.TryParseStructuredIdentifier("custom/a/b", out _, out _));
        Assert.False(AutomationTypeIdentifiers.TryParseStructuredIdentifier("service/onlyone", out _, out _));
        Assert.False(AutomationTypeIdentifiers.TryParseStructuredIdentifier("service/a..b/type", out _, out _));

        Assert.Throws<ArgumentException>(() => AutomationTypeIdentifiers.FormatStructuredIdentifier("a..b", "Type"));
        Assert.Throws<ArgumentException>(() => AutomationTypeIdentifiers.FormatStructuredIdentifier("Svc", "a..b"));
        Assert.False(AutomationTypeIdentifiers.IsValidIdentifierSegment(null));
        Assert.False(AutomationTypeIdentifiers.IsValidIdentifierSegment(new string('x', 130)));

        // AutomationTypeRegistry branches
        var registry = new AutomationTypeRegistry();
        Assert.False(registry.ValidateTypeDescriptor(null).IsValid);
        Assert.False(registry.ValidateTypeDescriptor(AutomationTypeDescriptor.Unknown("System.String")).IsValid);
        Assert.False(registry.ValidateTypeDescriptor(AutomationTypeDescriptor.Unknown("service/bad")).IsValid);
        Assert.False(registry.ValidateTypeDescriptor(AutomationTypeDescriptor.Unknown("unrecognized")).IsValid);

        // Invalid Void, Null, Primitive, Collection, Structured descriptors constructed directly
        var badVoid = new AutomationTypeDescriptor { Kind = AutomationTypeKind.Void, TypeId = "void", IsNullable = true, ElementType = AutomationTypeDescriptor.String };
        Assert.False(registry.ValidateTypeDescriptor(badVoid).IsValid);

        var badNull = new AutomationTypeDescriptor { Kind = AutomationTypeKind.Null, TypeId = "null", IsNullable = false };
        Assert.False(registry.ValidateTypeDescriptor(badNull).IsValid);

        var badPrim = new AutomationTypeDescriptor { Kind = AutomationTypeKind.Primitive, TypeId = "not-prim", ElementType = AutomationTypeDescriptor.String, ServiceId = "svc" };
        Assert.False(registry.ValidateTypeDescriptor(badPrim).IsValid);

        var badCollNullElem = new AutomationTypeDescriptor { Kind = AutomationTypeKind.Collection, TypeId = "collection", ElementType = null };
        Assert.False(registry.ValidateTypeDescriptor(badCollNullElem).IsValid);

        var badCollVoidElem = new AutomationTypeDescriptor { Kind = AutomationTypeKind.Collection, TypeId = "void[]", ElementType = AutomationTypeDescriptor.Void };
        Assert.False(registry.ValidateTypeDescriptor(badCollVoidElem).IsValid);

        var badStructId = new AutomationTypeDescriptor { Kind = AutomationTypeKind.Structured, TypeId = "bad-id" };
        Assert.False(registry.ValidateTypeDescriptor(badStructId).IsValid);

        var mismatchStruct = new AutomationTypeDescriptor
        {
            Kind = AutomationTypeKind.Structured,
            TypeId = "service/SvcA/TypeA",
            ServiceId = "SvcB",
            TypeName = "TypeB",
            SchemaVersion = "bad-ver"
        };
        Assert.False(registry.ValidateTypeDescriptor(mismatchStruct).IsValid);

        registry.RegisterStructuredType(new StructuredTypeDescriptor("SvcA", "TypeA", "1.0"));
        var futureMinorRef = AutomationTypeDescriptor.Structured("SvcA", "TypeA", schemaVersion: "1.5");
        Assert.False(registry.ValidateTypeDescriptor(futureMinorRef, requireRegisteredCustomTypes: true).IsValid);

        // ValidateStructuredTypeDescriptor branches
        Assert.False(registry.ValidateStructuredTypeDescriptor(null).IsValid);
        Assert.False(registry.ValidateStructuredTypeDescriptor(new StructuredTypeDescriptor { TypeId = "", ServiceId = "", TypeName = "" }).IsValid);
        Assert.False(registry.ValidateStructuredTypeDescriptor(new StructuredTypeDescriptor { TypeId = "service/System.Bad/T", ServiceId = "System.Bad", TypeName = "T" }).IsValid);
        Assert.False(registry.ValidateStructuredTypeDescriptor(new StructuredTypeDescriptor { TypeId = "service/a..b/T", ServiceId = "a..b", TypeName = "T" }).IsValid);

        var badPropsStruct = new StructuredTypeDescriptor
        {
            TypeId = "service/Wrong/Id",
            ServiceId = "SvcA",
            TypeName = "TypeA",
            SchemaVersion = "invalid-ver",
            Properties = new StructuredTypePropertyDescriptor[]
            {
                null!,
                new("", AutomationTypeDescriptor.String),
                new("123-invalid-name", AutomationTypeDescriptor.String),
                new("dupProp", AutomationTypeDescriptor.String),
                new("DUPPROP", null!),
                new("voidProp", AutomationTypeDescriptor.Void)
            }
        };
        var badPropsRes = registry.ValidateStructuredTypeDescriptor(badPropsStruct);
        Assert.False(badPropsRes.IsValid);
        Assert.True(badPropsRes.Errors.Count() >= 6);

        // TryResolveActionInputType / OutputType / ServicePropertyType error branches
        Assert.False(registry.TryResolveActionInputType("unregistered", "act", "p", out _, out _));
        Assert.False(registry.TryResolveActionOutputType("unregistered", "act", "out", out _, out _));
        Assert.False(registry.TryResolveServicePropertyType("unregistered", "prop", out _, out _));

        registry.RegisterService(new ServiceDescriptor(
            "svc-test",
            "Svc Test",
            Actions: new[]
            {
                new ActionDescriptor("no-params-act", Parameters: Array.Empty<ParameterDescriptor>(), Output: null),
                new ActionDescriptor(
                    "with-params-act",
                    Parameters: new[] { new ParameterDescriptor("p1", new PublicTypeDescriptor("string")) },
                    Output: new OutputDescriptor("out1", new PublicTypeDescriptor("int")))
            },
            Properties: new[]
            {
                new PropertyDescriptor("prop1", new PublicTypeDescriptor("bool"))
            }));

        Assert.False(registry.TryResolveActionInputType("svc-test", "missing-act", "p1", out _, out _));
        Assert.False(registry.TryResolveActionInputType("svc-test", "no-params-act", "p1", out _, out _));
        Assert.False(registry.TryResolveActionInputType("svc-test", "with-params-act", "nonexistent-port", out _, out _));
        Assert.True(registry.TryResolveActionInputType("svc-test", "with-params-act", null, out var p1Type, out _));
        Assert.Equal("string", p1Type!.TypeId);

        Assert.False(registry.TryResolveActionOutputType("svc-test", "missing-act", null, out _, out _));
        Assert.True(registry.TryResolveActionOutputType("svc-test", "no-params-act", null, out var voidOut, out _));
        Assert.Equal(AutomationTypeKind.Void, voidOut!.Kind);
        Assert.False(registry.TryResolveActionOutputType("svc-test", "with-params-act", "wrong-out-port", out _, out _));
        Assert.True(registry.TryResolveActionOutputType("svc-test", "with-params-act", "out1", out var intOut, out _));
        Assert.Equal("int", intOut!.TypeId);

        Assert.False(registry.TryResolveServicePropertyType("svc-test", "missing-prop", out _, out _));
        Assert.True(registry.TryResolveServicePropertyType("svc-test", "prop1", out var boolProp, out _));
        Assert.Equal("bool", boolProp!.TypeId);

        // AutomationTypeDescriptor & AutomationTypeCompatibility remaining branches
        Assert.Throws<ArgumentException>(() => AutomationTypeDescriptor.Primitive(""));
        Assert.Throws<ArgumentException>(() => AutomationTypeDescriptor.Primitive("not-a-prim"));
        Assert.Throws<ArgumentException>(() => AutomationTypeDescriptor.CollectionOf(AutomationTypeDescriptor.Void));
        Assert.Throws<ArgumentException>(() => AutomationTypeDescriptor.CollectionOf(AutomationTypeDescriptor.Null));
        Assert.Throws<InvalidOperationException>(() => AutomationTypeDescriptor.Void.WithNullability(true));
        Assert.Same(AutomationTypeDescriptor.Void, AutomationTypeDescriptor.Void.WithNullability(false));
        Assert.Same(AutomationTypeDescriptor.Null, AutomationTypeDescriptor.Null.WithNullability(false));

        Assert.Equal(AutomationTypeKind.Void, AutomationTypeDescriptor.FromPublicTypeDescriptor(new PublicTypeDescriptor("void")).Kind);
        Assert.Equal("object", AutomationTypeDescriptor.CollectionOf(AutomationTypeDescriptor.String).ToPublicTypeDescriptor().TypeIdentifier);
        Assert.Equal("service/Svc/T", AutomationTypeDescriptor.Structured("Svc", "T").ToPublicTypeDescriptor().TypeIdentifier);
        Assert.Equal("string", AutomationTypeDescriptor.String.ToPublicTypeDescriptor().TypeIdentifier);

        Assert.False(AutomationTypeDescriptor.TryParse("?", out _));
        Assert.False(AutomationTypeDescriptor.TryParse("string??", out _));
        Assert.False(AutomationTypeDescriptor.TryParse("[]", out _));
        Assert.False(AutomationTypeDescriptor.TryParse("void[]", out _));
        Assert.False(AutomationTypeDescriptor.TryParse("bad![]", out _));
        Assert.False(AutomationTypeDescriptor.TryParse("collection<>", out _));
        Assert.False(AutomationTypeDescriptor.TryParse("collection<void>", out _));
        Assert.False(AutomationTypeDescriptor.TryParse("collection<bad!>", out _));
        Assert.False(AutomationTypeDescriptor.TryParse("null?", out _));
        Assert.False(AutomationTypeDescriptor.TryParse("service/Svc/Type@bad", out _));
        Assert.False(AutomationTypeDescriptor.TryParse("service/bad", out _));
        Assert.Throws<FormatException>(() => AutomationTypeDescriptor.Parse("bad!"));
        Assert.False(AutomationTypeDescriptor.String.Equals(null));

        Assert.True(AutomationTypeCompatibility.IsAssignable(AutomationTypeDescriptor.Void, AutomationTypeDescriptor.Void));
        Assert.True(AutomationTypeCompatibility.IsAssignable(AutomationTypeDescriptor.Null, AutomationTypeDescriptor.Null));
        Assert.False(AutomationTypeCompatibility.IsAssignable(AutomationTypeDescriptor.String, AutomationTypeDescriptor.Null));
        Assert.False(AutomationTypeCompatibility.IsAssignable(AutomationTypeDescriptor.CollectionOf(AutomationTypeDescriptor.String), AutomationTypeDescriptor.String));
        Assert.False(AutomationTypeCompatibility.IsAssignable(AutomationTypeDescriptor.Structured("S", "T"), AutomationTypeDescriptor.Integer));
        Assert.Equal(
            TypeConversionKind.Explicit,
            AutomationTypeCompatibility.ClassifyConversion(
                AutomationTypeDescriptor.CollectionOf(AutomationTypeDescriptor.NullableString),
                AutomationTypeDescriptor.CollectionOf(AutomationTypeDescriptor.String)));
        Assert.True(AutomationTypeCompatibility.IsAssignable(
            AutomationTypeDescriptor.CollectionOf(AutomationTypeDescriptor.CollectionOf(AutomationTypeDescriptor.String)),
            AutomationTypeDescriptor.CollectionOf(AutomationTypeDescriptor.CollectionOf(AutomationTypeDescriptor.Object))));
        Assert.True(AutomationTypeCompatibility.IsAssignable(
            AutomationTypeDescriptor.CollectionOf(AutomationTypeDescriptor.Structured("S", "T", schemaVersion: "1.1")),
            AutomationTypeDescriptor.CollectionOf(AutomationTypeDescriptor.Structured("S", "T", schemaVersion: "1.0"))));

        var badVerStruct1 = new AutomationTypeDescriptor { Kind = AutomationTypeKind.Structured, TypeId = "service/S/T", SchemaVersion = "bad" };
        var badVerStruct2 = new AutomationTypeDescriptor { Kind = AutomationTypeKind.Structured, TypeId = "service/S/T", SchemaVersion = "1.0" };
        Assert.False(AutomationTypeCompatibility.IsAssignable(badVerStruct1, badVerStruct2));
        Assert.Equal(
            TypeConversionKind.Explicit,
            AutomationTypeCompatibility.ClassifyConversion(
                AutomationTypeDescriptor.Structured("S", "T", isNullable: true, schemaVersion: "1.1"),
                AutomationTypeDescriptor.Structured("S", "T", isNullable: false, schemaVersion: "1.0")));
        Assert.Equal(
            TypeConversionKind.Explicit,
            AutomationTypeCompatibility.ClassifyConversion(AutomationTypeDescriptor.NullableInteger, AutomationTypeDescriptor.Long));

        Assert.Equal(TypeConversionKind.Explicit, AutomationTypeCompatibility.ClassifyConversion(AutomationTypeDescriptor.Double, AutomationTypeDescriptor.Long));
        Assert.Equal(TypeConversionKind.Explicit, AutomationTypeCompatibility.ClassifyConversion(AutomationTypeDescriptor.Long, AutomationTypeDescriptor.Integer));
        Assert.Equal(TypeConversionKind.Explicit, AutomationTypeCompatibility.ClassifyConversion(AutomationTypeDescriptor.String, AutomationTypeDescriptor.Long));
        Assert.Equal(TypeConversionKind.Explicit, AutomationTypeCompatibility.ClassifyConversion(AutomationTypeDescriptor.String, AutomationTypeDescriptor.Double));
        Assert.Equal(TypeConversionKind.Explicit, AutomationTypeCompatibility.ClassifyConversion(AutomationTypeDescriptor.String, AutomationTypeDescriptor.Boolean));
        Assert.Equal(TypeConversionKind.Explicit, AutomationTypeCompatibility.ClassifyConversion(AutomationTypeDescriptor.String, AutomationTypeDescriptor.DateTime));
        Assert.Equal(TypeConversionKind.Explicit, AutomationTypeCompatibility.ClassifyConversion(AutomationTypeDescriptor.Long, AutomationTypeDescriptor.String));
        Assert.Equal(TypeConversionKind.Explicit, AutomationTypeCompatibility.ClassifyConversion(AutomationTypeDescriptor.Double, AutomationTypeDescriptor.String));
        Assert.Equal(TypeConversionKind.Explicit, AutomationTypeCompatibility.ClassifyConversion(AutomationTypeDescriptor.Boolean, AutomationTypeDescriptor.String));
        Assert.Equal(TypeConversionKind.Explicit, AutomationTypeCompatibility.ClassifyConversion(AutomationTypeDescriptor.DateTime, AutomationTypeDescriptor.String));
    }

    [Fact]
    public void AutomationGraphValidator_CoversAllControlFlowEdgePortAndTypeResolutionBranches()
    {
        var validator = new AutomationGraphValidator();

        // 1. Format versions & empty nodes with RequireNodes = false
        var noNodesGraph = new AutomationGraphDocument
        {
            FormatVersion = "0.0",
            Id = "invalid id!",
            Nodes = Array.Empty<AutomationGraphNode>()
        };
        var r1 = validator.Validate(noNodesGraph, new GraphValidationOptions { RequireNodes = false });
        Assert.Contains(r1.Errors, e => e.Code == GraphDiagnosticCodes.UnsupportedGraphFormatVersion);
        Assert.Contains(r1.Errors, e => e.Code == GraphDiagnosticCodes.InvalidGraphIdentity);

        var rSkipVer = validator.Validate(
            new AutomationGraphDocument { FormatVersion = "", Id = "g1", Nodes = Array.Empty<AutomationGraphNode>() },
            new GraphValidationOptions { ValidateFormatVersion = false, RequireNodes = false });
        Assert.True(rSkipVer.IsValid);

        // 2. Unknown node kinds (allowed as warning vs disallowed as error), AdditionalData secrets, control-flow self/missing refs
        var complexNodesGraph = new AutomationGraphDocument
        {
            FormatVersion = "0.1",
            Id = "complex-graph",
            EntrypointNodeId = null,
            Nodes = new[]
            {
                new AutomationGraphNode
                {
                    Id = "n-unknown",
                    Kind = "customKind",
                    AdditionalData = new Dictionary<string, object?> { ["secretValue"] = "123" }
                },
                new AutomationGraphNode
                {
                    Id = "n-act-empty",
                    Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference { ServiceId = "", ActionId = "" }
                },
                new AutomationGraphNode
                {
                    Id = "n-cond-self",
                    Kind = GraphNodeKinds.Condition,
                    ControlFlow = new GraphControlFlow
                    {
                        Condition = "true",
                        ThenNodeId = "n-cond-self",
                        ElseNodeId = "n-cond-self",
                        Branches = new[]
                        {
                            new GraphBranch { TargetNodeId = "n-cond-self" },
                            new GraphBranch { TargetNodeId = "missing-branch-target" }
                        }
                    }
                },
                new AutomationGraphNode
                {
                    Id = "n-loop-self",
                    Kind = GraphNodeKinds.Loop,
                    ControlFlow = new GraphControlFlow
                    {
                        BodyNodeId = "n-loop-self",
                        CompletedNodeId = "n-loop-self",
                        LoopKind = "unsupported-loop-kind"
                    }
                },
                new AutomationGraphNode
                {
                    Id = "n-loop-missing",
                    Kind = GraphNodeKinds.Loop,
                    ControlFlow = new GraphControlFlow
                    {
                        BodyNodeId = "missing-body",
                        CompletedNodeId = "missing-completed"
                    }
                }
            },
            Edges = new[]
            {
                new GraphEdge { SourceNodeId = "", TargetNodeId = "n-act-empty" },
                new GraphEdge { SourceNodeId = "n-act-empty", TargetNodeId = "" },
                new GraphEdge { SourceNodeId = "n-cond-self", SourcePort = "invalid-cond-port", TargetNodeId = "n-act-empty" },
                new GraphEdge { SourceNodeId = "n-loop-self", SourcePort = "invalid-loop-port", TargetNodeId = "n-act-empty" },
                new GraphEdge { SourceNodeId = "n-cond-self", SourcePort = GraphPortNames.Then, TargetNodeId = "n-act-empty" },
                new GraphEdge { SourceNodeId = "n-loop-self", SourcePort = GraphPortNames.Body, TargetNodeId = "n-act-empty" }
            }
        };

        var r2 = validator.Validate(complexNodesGraph, new GraphValidationOptions
        {
            AllowUnknownNodeKinds = true,
            RequireEntrypointNode = true,
            ValidateEdgePorts = true
        });
        Assert.False(r2.IsValid);
        Assert.Contains(r2.Warnings, w => w.Code == GraphDiagnosticCodes.InvalidGraphNodeKind);
        Assert.Contains(r2.Warnings, w => w.Code == GraphDiagnosticCodes.InvalidEdgePort);
        Assert.Contains(r2.Errors, e => e.Code == DiagnosticCodes.SecretValueNotAllowed);
        Assert.Contains(r2.Errors, e => e.Code == GraphDiagnosticCodes.SelfReferencingGraphNode);

        // 3. Value-flow port resolution and node type metadata branches
        var registry = new AutomationTypeRegistry();
        registry.RegisterVariable("regVar", AutomationTypeDescriptor.Integer);
        registry.RegisterService(new ServiceDescriptor(
            "Svc1",
            "Service 1",
            Actions: new[]
            {
                new ActionDescriptor(
                    "VoidAct",
                    Parameters: Array.Empty<ParameterDescriptor>(),
                    Output: null),
                new ActionDescriptor(
                    "CustomAct",
                    Parameters: new[] { new ParameterDescriptor("inCustom", new PublicTypeDescriptor("service/Svc1/UnregType")) },
                    Output: new OutputDescriptor("outCustom", new PublicTypeDescriptor("service/Svc1/UnregOut")))
            },
            Properties: new[]
            {
                new PropertyDescriptor("PropStr", new PublicTypeDescriptor("string"))
            }));

        var typeFlowGraph = new AutomationGraphDocument
        {
            FormatVersion = "0.1",
            Id = "type-flow",
            Nodes = new[]
            {
                new AutomationGraphNode
                {
                    Id = "seq-node",
                    Kind = GraphNodeKinds.Sequence
                },
                new AutomationGraphNode
                {
                    Id = "void-act",
                    Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference { ServiceId = "Svc1", ActionId = "VoidAct" }
                },
                new AutomationGraphNode
                {
                    Id = "custom-act",
                    Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference { ServiceId = "Svc1", ActionId = "CustomAct" }
                },
                new AutomationGraphNode
                {
                    Id = "missing-act-node",
                    Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference { ServiceId = "Svc1", ActionId = "NonExistentAction" }
                },
                new AutomationGraphNode
                {
                    Id = "unreg-svc-act",
                    Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference { ServiceId = "UnregSvc", ActionId = "Act" }
                },
                new AutomationGraphNode
                {
                    Id = "prop-void-hint",
                    Kind = GraphNodeKinds.Property,
                    Property = new GraphPropertyReference { ServiceId = "Svc1", PropertyId = "PropStr", TypeHint = "void" }
                },
                new AutomationGraphNode
                {
                    Id = "prop-incompat-hint",
                    Kind = GraphNodeKinds.Property,
                    Property = new GraphPropertyReference { ServiceId = "Svc1", PropertyId = "PropStr", TypeHint = "int" }
                },
                new AutomationGraphNode
                {
                    Id = "prop-missing-on-svc",
                    Kind = GraphNodeKinds.Property,
                    Property = new GraphPropertyReference { ServiceId = "Svc1", PropertyId = "MissingProp" }
                },
                new AutomationGraphNode
                {
                    Id = "prop-unreg-svc",
                    Kind = GraphNodeKinds.Property,
                    Property = new GraphPropertyReference { ServiceId = "UnregSvc", PropertyId = "P", TypeHint = "string" }
                },
                new AutomationGraphNode
                {
                    Id = "var-void-hint",
                    Kind = GraphNodeKinds.VariableRead,
                    Variable = new GraphVariableReference { VariableName = "regVar", TypeHint = "void" }
                },
                new AutomationGraphNode
                {
                    Id = "var-read-incompat",
                    Kind = GraphNodeKinds.VariableRead,
                    Variable = new GraphVariableReference { VariableName = "regVar", TypeHint = "bool" }
                },
                new AutomationGraphNode
                {
                    Id = "var-write-incompat",
                    Kind = GraphNodeKinds.VariableWrite,
                    Variable = new GraphVariableReference { VariableName = "regVar", TypeHint = "bool" }
                },
                new AutomationGraphNode
                {
                    Id = "explicit-ports-src",
                    Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference { ServiceId = "Svc1", ActionId = "VoidAct" },
                    Outputs = new Dictionary<string, AutomationTypeDescriptor>
                    {
                        ["onlyOut"] = AutomationTypeDescriptor.String
                    }
                },
                new AutomationGraphNode
                {
                    Id = "explicit-ports-tgt",
                    Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference { ServiceId = "Svc1", ActionId = "VoidAct" },
                    Inputs = new Dictionary<string, AutomationTypeDescriptor>
                    {
                        ["voidIn"] = AutomationTypeDescriptor.Void,
                        ["strIn"] = AutomationTypeDescriptor.String
                    }
                }
            },
            Edges = new[]
            {
                new GraphEdge { SourceNodeId = "seq-node", TargetNodeId = "void-act" },
                new GraphEdge { SourceNodeId = "void-act", TargetNodeId = "custom-act" },
                new GraphEdge { SourceNodeId = "explicit-ports-src", TargetNodeId = "prop-unreg-svc" },
                new GraphEdge { SourceNodeId = "explicit-ports-src", SourcePort = "missingOutPort", TargetNodeId = "explicit-ports-tgt" },
                new GraphEdge { SourceNodeId = "explicit-ports-src", TargetNodeId = "explicit-ports-tgt", TargetPort = "missingInPort" },
                new GraphEdge { SourceNodeId = "prop-incompat-hint", TargetNodeId = "var-write-incompat" }
            }
        };

        var r3 = validator.Validate(typeFlowGraph, new GraphValidationOptions
        {
            ValidateTypes = true,
            TypeRegistry = registry,
            RequireRegisteredCustomTypes = true,
            RequireRegisteredServiceMetadata = true
        });
        Assert.False(r3.IsValid);
        Assert.Contains(r3.Errors, e => e.Code == TypeDiagnosticCodes.InvalidPortTypeBinding);
        Assert.Contains(r3.Errors, e => e.Code == TypeDiagnosticCodes.MissingTypeMetadata);
        Assert.Contains(r3.Errors, e => e.Code == TypeDiagnosticCodes.IncompatibleType);

        // 4. Raw JSON secret check at root and node
        const string secretGraphJson = """
        {
          "formatVersion": "0.1",
          "id": "sec-graph",
          "apiKey": "leaked-root",
          "nodes": [
            {
              "id": "n1",
              "kind": "sequence",
              "password": "leaked-node"
            }
          ]
        }
        """;
        var r4 = validator.Validate(secretGraphJson);
        Assert.False(r4.IsValid);
        Assert.Equal(3, r4.Errors.Count(e => e.Code == DiagnosticCodes.SecretValueNotAllowed));
    }

    [Fact]
    public async Task AutomationPackageValidator_CoversArchiveAndWorkspaceReferencedGraphsAndScripts()
    {
        var validator = new AutomationPackageValidator();

        // Archive with shorthand and array entrypoints referencing both scripts and graphs
        using var mem = new MemoryStream();
        using (var zip = new ZipArchive(mem, ZipArchiveMode.Create, leaveOpen: true))
        {
            var idx = zip.CreateEntry("index.json");
            using (var w = new StreamWriter(idx.Open()))
            {
                w.Write("""
                {
                  "formatVersion": "0.1",
                  "id": "pkg-full",
                  "name": "Pkg Full",
                  "version": "1.0.0",
                  "entrypoint": "automation/graphs/main.json",
                  "entrypoints": [
                    { "kind": "script", "path": "automation/scripts/sub.json" },
                    { "kind": "graph", "path": "automation/graphs/sub.json" }
                  ]
                }
                """);
            }

            var g1 = zip.CreateEntry("automation/graphs/main.json");
            using (var w = new StreamWriter(g1.Open()))
            {
                w.Write("""{"formatVersion":"0.1","id":"main","nodes":[{"id":"n1","kind":"sequence"}]}""");
            }

            var g2 = zip.CreateEntry("automation/graphs/sub.json");
            using (var w = new StreamWriter(g2.Open()))
            {
                w.Write("""{"formatVersion":"0.1","id":"sub","nodes":[{"id":"n1","kind":"sequence"}]}""");
            }

            var s1 = zip.CreateEntry("automation/scripts/sub.json");
            using (var w = new StreamWriter(s1.Open()))
            {
                w.Write("""{"formatVersion":"0.1","id":"sub","nodes":[{"id":"n1","kind":"sequence"}]}""");
            }
        }

        mem.Position = 0;
        var res = await validator.ValidateArchiveAsync(mem);
        Assert.True(res.IsValid);

        // Archive with wrong-case INDEX.JSON
        using var caseMem = new MemoryStream();
        using (var zip = new ZipArchive(caseMem, ZipArchiveMode.Create, leaveOpen: true))
        {
            var idx = zip.CreateEntry("INDEX.JSON");
            using var w = new StreamWriter(idx.Open());
            w.Write("{}");
        }
        caseMem.Position = 0;
        var caseRes = await validator.ValidateArchiveAsync(caseMem);
        Assert.Contains(caseRes.Errors, e => e.Code == DiagnosticCodes.MissingIndexJson);

        // Archive with file/directory conflicts and non-json script/graph entrypoints
        using var conflictMem = new MemoryStream();
        using (var zip = new ZipArchive(conflictMem, ZipArchiveMode.Create, leaveOpen: true))
        {
            var e1 = zip.CreateEntry("dirConflict/");
            var e2 = zip.CreateEntry("dirConflict");
            using (var w = new StreamWriter(e2.Open())) w.Write("x");

            var e3 = zip.CreateEntry("fileConflict");
            using (var w = new StreamWriter(e3.Open())) w.Write("x");
            var e4 = zip.CreateEntry("fileConflict/");

            var e5 = zip.CreateEntry("a/b");
            using (var w = new StreamWriter(e5.Open())) w.Write("x");
            var e6 = zip.CreateEntry("a/b/c.txt");
            using (var w = new StreamWriter(e6.Open())) w.Write("x");

            var idx = zip.CreateEntry("index.json");
            using (var w = new StreamWriter(idx.Open()))
            {
                w.Write("""
                {
                  "formatVersion": "0.1",
                  "id": "conflict-pkg",
                  "name": "Conflict Pkg",
                  "version": "1.0.0",
                  "entrypoint": "automation/scripts/run.csx",
                  "entrypoints": [
                    { "kind": "script", "path": "automation/scripts/run.csx" },
                    { "kind": "graph", "path": "automation/graphs/custom.bin" }
                  ]
                }
                """);
            }
            var csx = zip.CreateEntry("automation/scripts/run.csx");
            using (var w = new StreamWriter(csx.Open())) w.Write("// script");
            var bin = zip.CreateEntry("automation/graphs/custom.bin");
            using (var w = new StreamWriter(bin.Open())) w.Write("bin");
        }
        conflictMem.Position = 0;
        var conflictRes = await validator.ValidateArchiveAsync(conflictMem);
        Assert.Contains(conflictRes.Errors, e => e.Code == DiagnosticCodes.FileDirectoryConflict);

        // Workspace edge cases: empty index.json and invalid JSON in index.json
        string tempWs = Path.Combine(Path.GetTempPath(), $"AutoValWs_{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(tempWs);
            string idxPath = Path.Combine(tempWs, "index.json");
            await File.WriteAllTextAsync(idxPath, "");
            var emptyIdxRes = await validator.ValidateWorkspaceAsync(tempWs);
            Assert.Contains(emptyIdxRes.Errors, e => e.Code == DiagnosticCodes.InvalidIndexJson);

            await File.WriteAllTextAsync(idxPath, "{bad json");
            var badIdxRes = await validator.ValidateWorkspaceAsync(tempWs);
            Assert.Contains(badIdxRes.Errors, e => e.Code == DiagnosticCodes.InvalidIndexJson);
        }
        finally
        {
            if (Directory.Exists(tempWs)) Directory.Delete(tempWs, recursive: true);
        }
    }
}
