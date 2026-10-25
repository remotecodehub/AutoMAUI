using System.Text.Json;
using AutoCore;
using AutoSerialization;
using Xunit;

namespace AutoSerialization.Tests;

public sealed class VariableBranchCoverageTests
{
    [Fact]
    public void VariableTypeHelper_InferValueType_HandlesAllValueKinds()
    {
        Assert.Equal(AutomationTypeDescriptor.Null, VariableTypeHelper.InferValueType(null));
        Assert.Equal(AutomationTypeDescriptor.String, VariableTypeHelper.InferValueType("hello"));
        Assert.Equal(AutomationTypeDescriptor.Boolean, VariableTypeHelper.InferValueType(true));
        Assert.Equal(AutomationTypeDescriptor.Integer, VariableTypeHelper.InferValueType(42));
        Assert.Equal(AutomationTypeDescriptor.Integer, VariableTypeHelper.InferValueType((short)12));
        Assert.Equal(AutomationTypeDescriptor.Integer, VariableTypeHelper.InferValueType((sbyte)5));
        Assert.Equal(AutomationTypeDescriptor.Integer, VariableTypeHelper.InferValueType((byte)1));
        Assert.Equal(AutomationTypeDescriptor.Long, VariableTypeHelper.InferValueType(1234567890123L));
        Assert.Equal(AutomationTypeDescriptor.Double, VariableTypeHelper.InferValueType(3.14));
        Assert.Equal(AutomationTypeDescriptor.Double, VariableTypeHelper.InferValueType(3.14f));
        Assert.Equal(AutomationTypeDescriptor.Double, VariableTypeHelper.InferValueType(100.50m));
        Assert.Equal(AutomationTypeDescriptor.DateTime, VariableTypeHelper.InferValueType(DateTime.UtcNow));
        Assert.Equal(AutomationTypeDescriptor.DateTime, VariableTypeHelper.InferValueType(DateTimeOffset.UtcNow));
        Assert.Equal(AutomationTypeDescriptor.Binary, VariableTypeHelper.InferValueType(new byte[] { 1, 2, 3 }));

        var dict = new Dictionary<string, object?> { ["key"] = "value" };
        Assert.Equal(AutomationTypeDescriptor.Object, VariableTypeHelper.InferValueType(dict));

        var intList = new List<int> { 1, 2, 3 };
        var colType = VariableTypeHelper.InferValueType(intList);
        Assert.Equal(AutomationTypeKind.Collection, colType.Kind);
        Assert.Equal(AutomationTypeDescriptor.Integer, colType.ElementType);

        var mixedList = new List<object?> { 1, "two", 3.0 };
        var mixedCol = VariableTypeHelper.InferValueType(mixedList);
        Assert.Equal(AutomationTypeKind.Collection, mixedCol.Kind);

        var emptyList = new List<object?>();
        var emptyCol = VariableTypeHelper.InferValueType(emptyList);
        Assert.Equal(AutomationTypeKind.Collection, emptyCol.Kind);
    }

    [Fact]
    public void VariableTypeHelper_GetCanonicalDefaultValue_HandlesAllDescriptors()
    {
        Assert.Null(VariableTypeHelper.GetCanonicalDefaultValue(AutomationTypeDescriptor.NullableString));
        Assert.Null(VariableTypeHelper.GetCanonicalDefaultValue(AutomationTypeDescriptor.NullableInteger));

        Assert.Equal(string.Empty, VariableTypeHelper.GetCanonicalDefaultValue(AutomationTypeDescriptor.String));
        Assert.Equal(0, VariableTypeHelper.GetCanonicalDefaultValue(AutomationTypeDescriptor.Integer));
        Assert.Equal(0L, VariableTypeHelper.GetCanonicalDefaultValue(AutomationTypeDescriptor.Long));
        Assert.Equal(0.0d, VariableTypeHelper.GetCanonicalDefaultValue(AutomationTypeDescriptor.Double));
        Assert.Equal(false, VariableTypeHelper.GetCanonicalDefaultValue(AutomationTypeDescriptor.Boolean));
        Assert.Equal(DateTimeOffset.UnixEpoch, VariableTypeHelper.GetCanonicalDefaultValue(AutomationTypeDescriptor.DateTime));
        Assert.Equal(Array.Empty<byte>(), VariableTypeHelper.GetCanonicalDefaultValue(AutomationTypeDescriptor.Binary));

        var objDef = VariableTypeHelper.GetCanonicalDefaultValue(AutomationTypeDescriptor.Object);
        Assert.IsAssignableFrom<IDictionary<string, object?>>(objDef);

        var colDef = VariableTypeHelper.GetCanonicalDefaultValue(AutomationTypeDescriptor.CollectionOf(AutomationTypeDescriptor.String));
        Assert.IsAssignableFrom<List<object?>>(colDef);

        var structType = AutomationTypeDescriptor.Structured("test", "Order");
        var structDef = VariableTypeHelper.GetCanonicalDefaultValue(structType);
        Assert.IsAssignableFrom<IDictionary<string, object?>>(structDef);
    }

    [Fact]
    public void VariableTypeHelper_UnwrapJsonElement_HandlesAllTokenKinds()
    {
        using var doc = JsonDocument.Parse("""
        {
            "nullVal": null,
            "trueVal": true,
            "falseVal": false,
            "strVal": "text",
            "intVal": 123,
            "longVal": 9876543210123,
            "doubleVal": 45.67,
            "arrVal": [1, 2, "three"],
            "objVal": { "nested": "data" }
        }
        """);

        var root = doc.RootElement;
        Assert.Null(VariableTypeHelper.UnwrapJsonElement(root.GetProperty("nullVal")));
        Assert.Equal(true, VariableTypeHelper.UnwrapJsonElement(root.GetProperty("trueVal")));
        Assert.Equal(false, VariableTypeHelper.UnwrapJsonElement(root.GetProperty("falseVal")));
        Assert.Equal("text", VariableTypeHelper.UnwrapJsonElement(root.GetProperty("strVal")));
        Assert.Equal(123, Convert.ToInt32(VariableTypeHelper.UnwrapJsonElement(root.GetProperty("intVal"))));
        Assert.Equal(9876543210123L, Convert.ToInt64(VariableTypeHelper.UnwrapJsonElement(root.GetProperty("longVal"))));
        Assert.Equal(45.67, (double)VariableTypeHelper.UnwrapJsonElement(root.GetProperty("doubleVal"))!, 2);

        var arr = VariableTypeHelper.UnwrapJsonElement(root.GetProperty("arrVal")) as List<object?>;
        Assert.NotNull(arr);
        Assert.Equal(3, arr.Count);

        var obj = VariableTypeHelper.UnwrapJsonElement(root.GetProperty("objVal")) as Dictionary<string, object?>;
        Assert.NotNull(obj);
        Assert.Equal("data", obj["nested"]);

        // Non-JsonElement passthrough
        Assert.Equal("raw", VariableTypeHelper.UnwrapJsonElement("raw"));
    }

    [Fact]
    public void VariableTypeHelper_ValidationAndNormalization_DateTimeAndBytesAndCollections()
    {
        // DateTime
        Assert.True(VariableTypeHelper.TryValidateAndNormalizeValue("2026-10-24T12:00:00Z", AutomationTypeDescriptor.DateTime, out var normDt, out _));
        Assert.IsType<DateTimeOffset>(normDt);

        Assert.True(VariableTypeHelper.TryValidateAndNormalizeValue(new DateTime(2026, 10, 24, 0, 0, 0, DateTimeKind.Unspecified), AutomationTypeDescriptor.DateTime, out _, out _));
        Assert.True(VariableTypeHelper.TryValidateAndNormalizeValue(DateTimeOffset.UtcNow, AutomationTypeDescriptor.DateTime, out _, out _));
        Assert.False(VariableTypeHelper.TryValidateAndNormalizeValue("not-a-date", AutomationTypeDescriptor.DateTime, out _, out var dtErr));
        Assert.NotNull(dtErr);

        // Bytes
        byte[] rawBytes = [1, 2, 3, 4];
        Assert.True(VariableTypeHelper.TryValidateAndNormalizeValue(rawBytes, AutomationTypeDescriptor.Binary, out var normBytes, out _));
        Assert.Equal(rawBytes, normBytes);

        string b64 = Convert.ToBase64String(rawBytes);
        Assert.True(VariableTypeHelper.TryValidateAndNormalizeValue(b64, AutomationTypeDescriptor.Binary, out var normB64, out _));
        Assert.Equal(rawBytes, normB64);

        Assert.False(VariableTypeHelper.TryValidateAndNormalizeValue("not-base64!@@#$", AutomationTypeDescriptor.Binary, out _, out var bErr));
        Assert.NotNull(bErr);

        // Collection
        var intColType = AutomationTypeDescriptor.CollectionOf(AutomationTypeDescriptor.Integer);
        Assert.True(VariableTypeHelper.TryValidateAndNormalizeValue(new int[] { 10, 20, 30 }, intColType, out var normCol, out _));
        Assert.IsType<List<object?>>(normCol);

        Assert.False(VariableTypeHelper.TryValidateAndNormalizeValue(new object[] { 10, "not-an-int" }, intColType, out _, out var colErr));
        Assert.NotNull(colErr);

        Assert.False(VariableTypeHelper.TryValidateAndNormalizeValue("string-is-not-col", intColType, out _, out _));
        Assert.False(VariableTypeHelper.TryValidateAndNormalizeValue(rawBytes, intColType, out _, out _));

        // Structured
        var structType = AutomationTypeDescriptor.Structured("test", "Order");
        var validDict = new Dictionary<string, object?> { ["id"] = "ORD-1" };
        Assert.True(VariableTypeHelper.TryValidateAndNormalizeValue(validDict, structType, out var normStruct, out _));
        Assert.NotNull(normStruct);

        var legacyDict = new System.Collections.Hashtable { ["id"] = "ORD-2" };
        Assert.True(VariableTypeHelper.TryValidateAndNormalizeValue(legacyDict, structType, out _, out _));

        Assert.False(VariableTypeHelper.TryValidateAndNormalizeValue(12345, structType, out _, out var structErr));
        Assert.NotNull(structErr);
    }

    [Fact]
    public void VariableTypeHelper_IsValidIdentifier_ValidatesFormatProperly()
    {
        Assert.False(VariableTypeHelper.IsValidIdentifier(null));
        Assert.False(VariableTypeHelper.IsValidIdentifier(""));
        Assert.False(VariableTypeHelper.IsValidIdentifier("   "));
        Assert.False(VariableTypeHelper.IsValidIdentifier(new string('a', 129)));
        Assert.False(VariableTypeHelper.IsValidIdentifier("123abc"));
        Assert.False(VariableTypeHelper.IsValidIdentifier("var-name"));
        Assert.False(VariableTypeHelper.IsValidIdentifier("var name"));
        Assert.False(VariableTypeHelper.IsValidIdentifier("var.name"));

        Assert.True(VariableTypeHelper.IsValidIdentifier("varName"));
        Assert.True(VariableTypeHelper.IsValidIdentifier("_privateVar"));
        Assert.True(VariableTypeHelper.IsValidIdentifier("Batch123_Count"));
    }

    [Fact]
    public void AutomationVariableDeclaration_PropertiesAndLifetimeResolution()
    {
        var decl = new AutomationVariableDeclaration
        {
            Name = "Counter",
            Type = "int",
            Scope = "workflow",
            ReadOnly = true,
            DefaultValue = 10,
            HasExplicitNullDefault = false
        };

        Assert.Equal("Counter", decl.Name);
        Assert.Equal("int", decl.Type);
        Assert.True(decl.ReadOnly);
        Assert.Equal(VariableLifetime.Workflow, decl.GetLifetime(VariableScope.Package));
        Assert.True(decl.TryResolveScope(VariableScope.Package, out var resolvedScope));
        Assert.Equal(VariableScope.Workflow, resolvedScope);
        Assert.True(decl.TryResolveTypeDescriptor(out var typeDesc));
        Assert.Equal(AutomationTypeDescriptor.Integer, typeDesc);

        var invalidScopeDecl = new AutomationVariableDeclaration
        {
            Name = "BadScope",
            Type = "string",
            Scope = "unknown_scope"
        };
        Assert.Equal(VariableLifetime.Run, invalidScopeDecl.GetLifetime(VariableScope.Package));
    }

    [Fact]
    public void AutomationVariableStore_CircularDependencies_EmitsVAR015()
    {
        var store = new AutomationVariableStore();
        var result = store.InitializeVariables([
            new AutomationVariableDeclaration { Name = "A", Type = "int", InitialExpression = "B + 1" },
            new AutomationVariableDeclaration { Name = "B", Type = "int", InitialExpression = "A + 1" }
        ]);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == VariableDiagnosticCodes.CircularVariableInitialization);
    }

    [Fact]
    public void AutomationVariableStore_OrderedDependencies_InitializesInTopologicalOrder()
    {
        var store = new AutomationVariableStore();
        var result = store.InitializeVariables([
            new AutomationVariableDeclaration { Name = "C", Type = "int", InitialExpression = "B * 2" },
            new AutomationVariableDeclaration { Name = "A", Type = "int", DefaultValue = 5 },
            new AutomationVariableDeclaration { Name = "B", Type = "int", InitialExpression = "A + 10" }
        ]);

        Assert.True(result.IsValid, string.Join("; ", result.Diagnostics.Select(d => d.ToString())));
        Assert.Equal(5, store.Get<int>("A"));
        Assert.Equal(15, store.Get<int>("B"));
        Assert.Equal(30, store.Get<int>("C"));
    }

    [Fact]
    public void AutomationVariableStore_EnvironmentFallbackAndRequired_EmitsExpectedDiagnostics()
    {
        var env = new DictionaryEnvironmentVariableProvider();
        var store = new AutomationVariableStore();

        // 1. Missing required env var -> VAR008
        var res1 = store.InitializeVariables([
            new AutomationVariableDeclaration
            {
                Name = "ApiKey",
                Type = "string",
                EnvironmentVariable = "NON_EXISTENT_API_KEY",
                Required = true
            }
        ], environmentProvider: env);

        Assert.False(res1.IsValid);
        Assert.Contains(res1.Diagnostics, d => d.Code == VariableDiagnosticCodes.MissingRequiredEnvironmentVariable);

        // 2. Missing optional env var with default fallback -> succeeds
        var store2 = new AutomationVariableStore();
        var res2 = store2.InitializeVariables([
            new AutomationVariableDeclaration
            {
                Name = "Port",
                Type = "int",
                EnvironmentVariable = "OPTIONAL_PORT",
                DefaultValue = 8080,
                Required = false
            }
        ], environmentProvider: env);

        Assert.True(res2.IsValid);
        Assert.Equal(8080, store2.Get<int>("Port"));

        // 3. Non-nullable variable with explicit null default -> VAR005
        var store3 = new AutomationVariableStore();
        var res3 = store3.InitializeVariables([
            new AutomationVariableDeclaration
            {
                Name = "Count",
                Type = "int",
                DefaultValue = null,
                HasExplicitNullDefault = true
            }
        ]);

        Assert.False(res3.IsValid);
        Assert.Contains(res3.Diagnostics, d => d.Code == VariableDiagnosticCodes.IncompatibleInitialValue);
    }

    [Fact]
    public void AutomationVariableStore_LoopIterationScope_AdvanceAndDisposed_EmitsDiagnostics()
    {
        var store = new AutomationVariableStore();
        store.InitializeVariables([
            new AutomationVariableDeclaration { Name = "Total", Type = "int", DefaultValue = 0 }
        ]);

        using (var loop = store.BeginLoopIterationScope("item", AutomationTypeDescriptor.Integer, 10, out var initDiag, "idx", 0))
        {
            Assert.True(initDiag.IsValid);
            Assert.Equal(0, store.Get<int>("idx"));
            Assert.Equal(10, store.Get<int>("item"));

            // Advancing iteration updates values
            Assert.True(loop.TryAdvanceIteration(42, 1, out var advDiag));
            Assert.Null(advDiag);
            Assert.Equal(42, store.Get<int>("item"));
            Assert.Equal(1, store.Get<int>("idx"));

            // Advancing with incompatible value fails with VAR006
            Assert.False(loop.TryAdvanceIteration("not-an-int", 2, out var badAdvDiag));
            Assert.NotNull(badAdvDiag);
            Assert.Equal(VariableDiagnosticCodes.IncompatibleVariableAssignment, badAdvDiag.Code);
        }

        // After loop exit, accessing loop variables emits VAR011
        Assert.False(store.TryGetValue("item", out _, out var itemDiag));
        Assert.NotNull(itemDiag);
        Assert.Equal(VariableDiagnosticCodes.InaccessibleVariableScope, itemDiag.Code);
    }

    [Fact]
    public void AutomationVariableStore_GraphVariableReadAndWriteNodes_ValidationAndExecution()
    {
        var store = new AutomationVariableStore();
        store.InitializeVariables([
            new AutomationVariableDeclaration { Name = "Counter", Type = "int", DefaultValue = 10 },
            new AutomationVariableDeclaration { Name = "ConstVar", Type = "string", DefaultValue = "fixed", ReadOnly = true }
        ]);

        // 1. Read node missing Variable
        var invalidReadNode = new AutomationGraphNode { Id = "read1", Kind = GraphNodeKinds.VariableRead };
        Assert.False(store.ExecuteGraphVariableRead(invalidReadNode, out _, out var diag1));
        Assert.Contains(diag1.Diagnostics, d => d.Code == VariableDiagnosticCodes.InvalidVariableIdentifier);

        // 2. Read node with incompatible typeHint
        var badHintReadNode = new AutomationGraphNode
        {
            Id = "read2",
            Kind = GraphNodeKinds.VariableRead,
            Variable = new GraphVariableReference { VariableName = "Counter", TypeHint = "string" }
        };
        Assert.False(store.ExecuteGraphVariableRead(badHintReadNode, out _, out var diag2));
        Assert.Contains(diag2.Diagnostics, d => d.Code == VariableDiagnosticCodes.IncompatibleVariableAssignment);

        // 3. Valid read node
        var validReadNode = new AutomationGraphNode
        {
            Id = "read3",
            Kind = GraphNodeKinds.VariableRead,
            Variable = new GraphVariableReference { VariableName = "Counter", TypeHint = "int" }
        };
        Assert.True(store.ExecuteGraphVariableRead(validReadNode, out var readVal, out var diag3));
        Assert.True(diag3.IsValid);
        Assert.Equal(10, readVal);

        // 4. Write node missing Variable
        var invalidWriteNode = new AutomationGraphNode { Id = "write1", Kind = GraphNodeKinds.VariableWrite };
        Assert.False(store.ExecuteGraphVariableWrite(invalidWriteNode, null, null, out _, out var diag4));
        Assert.Contains(diag4.Diagnostics, d => d.Code == VariableDiagnosticCodes.InvalidVariableIdentifier);

        // 5. Write node to read-only variable -> VAR012
        var readOnlyWriteNode = new AutomationGraphNode
        {
            Id = "write2",
            Kind = GraphNodeKinds.VariableWrite,
            Variable = new GraphVariableReference { VariableName = "ConstVar", Value = "new" }
        };
        Assert.False(store.ExecuteGraphVariableWrite(readOnlyWriteNode, null, null, out _, out var diag5));
        Assert.Contains(diag5.Diagnostics, d => d.Code == VariableDiagnosticCodes.ReadOnlyVariableAssignment);

        // 6. Valid write node with literal
        var validWriteNode = new AutomationGraphNode
        {
            Id = "write3",
            Kind = GraphNodeKinds.VariableWrite,
            Variable = new GraphVariableReference { VariableName = "Counter", Value = 50 }
        };
        Assert.True(store.ExecuteGraphVariableWrite(validWriteNode, null, null, out var writtenVal, out var diag6), string.Join("; ", diag6.Diagnostics.Select(d => d.ToString())));
        Assert.True(diag6.IsValid);
        Assert.Equal(50, writtenVal);
        Assert.Equal(50, store.Get<int>("Counter"));

        // 7. Write node with incoming edge value
        var edgeWriteNode = new AutomationGraphNode
        {
            Id = "write4",
            Kind = GraphNodeKinds.VariableWrite,
            Variable = new GraphVariableReference { VariableName = "Counter" }
        };
        Assert.True(store.ExecuteGraphVariableWrite(edgeWriteNode, 99, AutomationTypeDescriptor.Integer, out var edgeVal, out var diag7));
        Assert.True(diag7.IsValid);
        Assert.Equal(99, edgeVal);
        Assert.Equal(99, store.Get<int>("Counter"));
    }

    [Fact]
    public void AutomationVariableStore_ScriptParameterValue_AllVariants()
    {
        var store = new AutomationVariableStore();
        store.InitializeVariables([
            new AutomationVariableDeclaration { Name = "ActivePort", Type = "int", DefaultValue = 5432 }
        ]);
        store.PropagateNodeOutput("node1", "result", "OUTPUT_VAL", AutomationTypeDescriptor.String, null, out _);

        // Variable variant
        Assert.True(store.ResolveScriptParameterValue(
            ScriptParameterValue.FromVariable("ActivePort"),
            out var varVal,
            out _,
            AutomationTypeDescriptor.Integer));
        Assert.Equal(5432, varVal);

        Assert.False(store.ResolveScriptParameterValue(
            ScriptParameterValue.FromVariable("NonExistent"),
            out _,
            out var badVarDiag));
        Assert.Contains(badVarDiag.Diagnostics, d => d.Code == VariableDiagnosticCodes.UnresolvedVariableReference);

        // Node output variant
        Assert.True(store.ResolveScriptParameterValue(
            ScriptParameterValue.FromNodeOutput("node1", "result"),
            out var nodeVal,
            out _,
            AutomationTypeDescriptor.String));
        Assert.Equal("OUTPUT_VAL", nodeVal);

        Assert.False(store.ResolveScriptParameterValue(
            ScriptParameterValue.FromNodeOutput("node1", "missing_port"),
            out _,
            out var badPortDiag));
        Assert.Contains(badPortDiag.Diagnostics, d => d.Code == DiagnosticCodes.EvaluationContextValueNotFound);

        // Literal variant
        Assert.True(store.ResolveScriptParameterValue(
            ScriptParameterValue.FromLiteral("literal string"),
            out var litVal,
            out _,
            AutomationTypeDescriptor.String));
        Assert.Equal("literal string", litVal);

        Assert.False(store.ResolveScriptParameterValue(
            ScriptParameterValue.FromLiteral("not-an-int"),
            out _,
            out var badLitDiag,
            AutomationTypeDescriptor.Integer));
        Assert.Contains(badLitDiag.Diagnostics, d => d.Code == VariableDiagnosticCodes.IncompatibleVariableAssignment);
    }

    [Fact]
    public void AutomationVariableStore_ServicePropertiesAndExplicitScopes()
    {
        var store = new AutomationVariableStore();
        store.InitializeVariables([
            new AutomationVariableDeclaration { Name = "PkgVar", Type = "string", DefaultValue = "pkg" }
        ]);

        store.SetServiceProperty("acme.orders", "timeout", 30);
        Assert.True(store.TryGetProperty("acme.orders", "timeout", out var propVal));
        Assert.Equal(30, propVal);

        Assert.True(store.TryGet<string>("PkgVar", out var retrieved));
        Assert.Equal("pkg", retrieved);
        Assert.False(store.TryGet<int>("PkgVar", out _));

        var all = store.GetAll();
        Assert.True(all.ContainsKey("PkgVar"));

        store.Set("PkgVar", "new_pkg");
        Assert.Equal("new_pkg", store.Get<string>("PkgVar"));

        // ScopeLease
        using (var wfLease = store.BeginWorkflowScope([], out _))
        {
            Assert.True(store.HasActiveWorkflowScope);
            using (var localLease = store.BeginLocalScope([], out _))
            {
                Assert.Equal(1, store.ActiveLocalScopeDepth);
            }
            Assert.Equal(0, store.ActiveLocalScopeDepth);
        }
        Assert.False(store.HasActiveWorkflowScope);
    }

    [Fact]
    public void AutomationVariableStore_InitializeEnvironment_Coverage()
    {
        var store = new AutomationVariableStore();
        Assert.True(store.InitializeEnvironment(null).IsValid);

        var envProvider = new DictionaryEnvironmentVariableProvider(new Dictionary<string, string?>
        {
            ["VALID_VAR"] = "test-val",
            ["FAIL_CONVERT"] = "not-an-int"
        });

        var res = store.InitializeEnvironment([
            (AutomationEnvironmentVariableDeclaration)null!,
            new AutomationEnvironmentVariableDeclaration { Name = "invalid-name!", Type = "string" },
            new AutomationEnvironmentVariableDeclaration { Name = "VALID_VAR", Type = "string" },
            new AutomationEnvironmentVariableDeclaration { Name = "VALID_VAR", Type = "string" }, // duplicate
            new AutomationEnvironmentVariableDeclaration { Name = "BAD_TYPE", Type = "unsupported_type_xyz" },
            new AutomationEnvironmentVariableDeclaration { Name = "FAIL_CONVERT", Type = "int" }
        ], envProvider);

        Assert.False(res.IsValid);
        Assert.Contains(res.Diagnostics, d => d.Code == VariableDiagnosticCodes.InvalidVariableIdentifier);
        Assert.Contains(res.Diagnostics, d => d.Code == VariableDiagnosticCodes.DuplicateVariableInScope);
        Assert.Contains(res.Diagnostics, d => d.Code == VariableDiagnosticCodes.UnsupportedVariableType);
        Assert.Contains(res.Diagnostics, d => d.Code == VariableDiagnosticCodes.EnvironmentValueConversionFailed);

        Assert.True(store.TryGetValue("VALID_VAR", out var val, out _));
        Assert.Equal("test-val", val);
    }

    [Fact]
    public void AutomationVariableStore_InitializeVariables_ScopeErrorsAndShadowing()
    {
        var store = new AutomationVariableStore();
        Assert.True(store.InitializeVariables(null).IsValid);

        // Cannot initialize directly into Environment scope
        var badScopeRes = store.InitializeVariables([], VariableScope.Environment);
        Assert.False(badScopeRes.IsValid);
        Assert.Contains(badScopeRes.Diagnostics, d => d.Code == VariableDiagnosticCodes.InvalidVariableScope);

        // Initialize read-only variable in package scope
        var initPkg = store.InitializeVariables([
            new AutomationVariableDeclaration { Name = "ReadOnlyPkg", Type = "string", DefaultValue = "locked", ReadOnly = true }
        ]);
        Assert.True(initPkg.IsValid);

        // Shadowing read-only package var in workflow scope fails with VAR014
        using (store.BeginWorkflowScope([], out _))
        {
            var shadowRes = store.InitializeVariables([
                new AutomationVariableDeclaration { Name = "ReadOnlyPkg", Type = "string", DefaultValue = "shadow_attempt", Scope = "workflow" }
            ], VariableScope.Workflow);
            Assert.False(shadowRes.IsValid);
            Assert.Contains(shadowRes.Diagnostics, d => d.Code == VariableDiagnosticCodes.ConflictingVariableDeclaration);
        }

        // Both environmentVariable and initialExpression fails with VAR014
        var conflictRes = store.InitializeVariables([
            new AutomationVariableDeclaration
            {
                Name = "BothBindings",
                Type = "string",
                EnvironmentVariable = "ENV_VAR",
                InitialExpression = "\"hello\""
            }
        ]);
        Assert.False(conflictRes.IsValid);
        Assert.Contains(conflictRes.Diagnostics, d => d.Code == VariableDiagnosticCodes.ConflictingVariableDeclaration);
    }

    [Fact]
    public void AutomationVariableStore_ExpressionEvaluationContext_PropertyResolution()
    {
        var store = new AutomationVariableStore();
        store.InitializeVariables([
            new AutomationVariableDeclaration { Name = "VarOne", Type = "string", DefaultValue = "val1" }
        ]);

        Assert.True(store.TryResolveVariable("VarOne", out var resolvedVar));
        Assert.Equal("val1", resolvedVar.Value);

        Assert.False(store.TryResolveVariable("NonExistent", out _));

        // Node outputs: direct and default port
        var dictData = new Dictionary<string, object?> { ["status"] = "OK", ["code"] = 200 };
        store.PropagateNodeOutput("nodeA", GraphPortNames.Output, dictData, AutomationTypeDescriptor.Object, null, out _);
        store.PropagateNodeOutput("nodeA", "customPort", 999, AutomationTypeDescriptor.Integer, null, out _);

        // Direct port lookup
        Assert.True(store.TryResolveNodeOutput("nodeA", "customPort", out var customPortVal));
        Assert.Equal(999, customPortVal.Value);

        // Property access via default output port
        Assert.True(store.TryResolveNodeOutput("nodeA", "status", out var statusVal));
        Assert.Equal("OK", statusVal.Value);

        Assert.False(store.TryResolveNodeOutput("nodeA", "non_existent_prop", out _));
        Assert.False(store.TryResolveNodeOutput("", "output", out _));
        Assert.False(store.TryResolveNodeOutput("nodeA", "", out _));

        // TryResolveProperty edge cases
        Assert.False(store.TryResolveProperty(ExpressionValue.Null, "prop", out _));
        Assert.False(store.TryResolveProperty(ExpressionValue.FromObject(dictData), "", out _));

        var typedDict = new Dictionary<string, ExpressionValue> { ["inner"] = ExpressionValue.FromString("inner_val") };
        Assert.True(store.TryResolveProperty(new ExpressionValue(typedDict, AutomationTypeDescriptor.Structured("runtime", "Object")), "inner", out var innerVal));
        Assert.Equal("inner_val", innerVal.Value);

        var structured = new ExpressionStructuredValue("service", "Type", new Dictionary<string, ExpressionValue>
        {
            ["field"] = ExpressionValue.FromInt(42)
        });
        Assert.True(store.TryResolveProperty(ExpressionValue.FromStructured(structured), "field", out var structFieldVal));
        Assert.Equal(42, structFieldVal.Value);
    }

    [Fact]
    public void VariableTypeHelper_NumericCoercionsAndDescribeKind_Coverage()
    {
        // TryCoerceToInt64
        Assert.True(VariableTypeHelper.TryValidateAndNormalizeValue((short)10, AutomationTypeDescriptor.Long, out var norm1, out _));
        Assert.Equal(10L, norm1);
        Assert.True(VariableTypeHelper.TryValidateAndNormalizeValue((sbyte)5, AutomationTypeDescriptor.Long, out var norm2, out _));
        Assert.Equal(5L, norm2);
        Assert.True(VariableTypeHelper.TryValidateAndNormalizeValue((byte)2, AutomationTypeDescriptor.Long, out var norm3, out _));
        Assert.Equal(2L, norm3);
        Assert.True(VariableTypeHelper.TryValidateAndNormalizeValue(100.0d, AutomationTypeDescriptor.Long, out var norm4, out _));
        Assert.Equal(100L, norm4);
        Assert.True(VariableTypeHelper.TryValidateAndNormalizeValue(100.0m, AutomationTypeDescriptor.Long, out var norm5, out _));
        Assert.Equal(100L, norm5);

        Assert.False(VariableTypeHelper.TryValidateAndNormalizeValue(100.5d, AutomationTypeDescriptor.Long, out _, out _));
        Assert.False(VariableTypeHelper.TryValidateAndNormalizeValue(100.5m, AutomationTypeDescriptor.Long, out _, out _));
        Assert.False(VariableTypeHelper.TryValidateAndNormalizeValue(double.NaN, AutomationTypeDescriptor.Long, out _, out _));

        // TryCoerceToDouble
        Assert.True(VariableTypeHelper.TryValidateAndNormalizeValue(25.5f, AutomationTypeDescriptor.Double, out var normD1, out _));
        Assert.True(VariableTypeHelper.TryValidateAndNormalizeValue(50L, AutomationTypeDescriptor.Double, out var normD2, out _));
        Assert.True(VariableTypeHelper.TryValidateAndNormalizeValue((short)10, AutomationTypeDescriptor.Double, out var normD3, out _));
        Assert.True(VariableTypeHelper.TryValidateAndNormalizeValue((byte)5, AutomationTypeDescriptor.Double, out var normD4, out _));

        Assert.False(VariableTypeHelper.TryValidateAndNormalizeValue(float.NaN, AutomationTypeDescriptor.Double, out _, out _));
        Assert.False(VariableTypeHelper.TryValidateAndNormalizeValue(double.PositiveInfinity, AutomationTypeDescriptor.Double, out _, out _));

        // TryCoerceToInt32
        Assert.True(VariableTypeHelper.TryValidateAndNormalizeValue(50L, AutomationTypeDescriptor.Integer, out var normI1, out _));
        Assert.Equal(50, normI1);
        Assert.False(VariableTypeHelper.TryValidateAndNormalizeValue(long.MaxValue, AutomationTypeDescriptor.Integer, out _, out _));
        Assert.False(VariableTypeHelper.TryValidateAndNormalizeValue(double.NaN, AutomationTypeDescriptor.Integer, out _, out _));
        Assert.False(VariableTypeHelper.TryValidateAndNormalizeValue(50.5d, AutomationTypeDescriptor.Integer, out _, out _));
        Assert.False(VariableTypeHelper.TryValidateAndNormalizeValue(50.5m, AutomationTypeDescriptor.Integer, out _, out _));
    }

    [Fact]
    public void AutomationVariableStore_TryResolveInExplicitScope_CoversAllScopes()
    {
        var store = new AutomationVariableStore();
        store.InitializeEnvironment([
            new AutomationEnvironmentVariableDeclaration { Name = "EnvVar", Type = "string", DefaultValue = "env_val" }
        ]);

        store.InitializeVariables([
            new AutomationVariableDeclaration { Name = "PkgVar", Type = "string", DefaultValue = "pkg_val" }
        ]);

        using (store.BeginWorkflowScope([
            new AutomationVariableDeclaration { Name = "WfVar", Type = "string", DefaultValue = "wf_val", Scope = "workflow" }
        ], out _))
        {
            using (store.BeginLocalScope([
                new AutomationVariableDeclaration { Name = "LocalVar", Type = "string", DefaultValue = "local_val", Scope = "local" }
            ], out _))
            {
                Assert.True(store.TryGetValue("EnvVar", out var v1, out _, VariableScope.Environment));
                Assert.Equal("env_val", v1);

                Assert.True(store.TryGetValue("PkgVar", out var v2, out _, VariableScope.Package));
                Assert.Equal("pkg_val", v2);

                Assert.True(store.TryGetValue("WfVar", out var v3, out _, VariableScope.Workflow));
                Assert.Equal("wf_val", v3);

                Assert.True(store.TryGetValue("LocalVar", out var v4, out _, VariableScope.Local));
                Assert.Equal("local_val", v4);

                Assert.False(store.TryGetValue("LocalVar", out _, out _, VariableScope.Package));
                Assert.False(store.TryGetValue("PkgVar", out _, out _, VariableScope.Local));
            }
        }
    }
}
