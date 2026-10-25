using System.Globalization;
using AutoCore;
using Xunit;

namespace AutoSerialization.Tests;

public class VariableEnvironmentIntegrationTests
{
    [Fact]
    public void EnvironmentProviders_NullDictionaryAndSystem_ProvideIsolatedOrHostValues()
    {
        // NullEnvironmentVariableProvider always returns false and empty
        Assert.False(NullEnvironmentVariableProvider.Instance.TryGetEnvironmentVariable("ANY_VAR", out var nullVal));
        Assert.Null(nullVal);
        Assert.Empty(NullEnvironmentVariableProvider.Instance.GetAll());

        // DictionaryEnvironmentVariableProvider is isolated and case-insensitive by default
        var dictProvider = new DictionaryEnvironmentVariableProvider(
        [
            new KeyValuePair<string, string?>("API_PORT", "8080"),
            new KeyValuePair<string, string?>("EMPTY_VAR", ""),
            new KeyValuePair<string, string?>("NULL_VAR", null)
        ]);

        Assert.True(dictProvider.TryGetEnvironmentVariable("api_port", out var portVal));
        Assert.Equal("8080", portVal);

        Assert.True(dictProvider.TryGetEnvironmentVariable("EMPTY_VAR", out var emptyVal));
        Assert.Equal("", emptyVal);

        Assert.False(dictProvider.TryGetEnvironmentVariable("NULL_VAR", out var missingNull));
        Assert.Null(missingNull);

        Assert.False(dictProvider.TryGetEnvironmentVariable("   ", out _));

        dictProvider.Set("DYNAMIC_FLAG", "true");
        Assert.True(dictProvider.TryGetEnvironmentVariable("dynamic_flag", out var dynVal));
        Assert.Equal("true", dynVal);
        Assert.True(dictProvider.GetAll().ContainsKey("DYNAMIC_FLAG"));

        // SystemEnvironmentVariableProvider handles null/whitespace safely without throwing
        Assert.False(SystemEnvironmentVariableProvider.Instance.TryGetEnvironmentVariable("", out _));
        Assert.False(SystemEnvironmentVariableProvider.Instance.TryGetEnvironmentVariable("__AUTOMAUI_NONEXISTENT_ENV_VAR_777__", out _));
        Assert.NotNull(SystemEnvironmentVariableProvider.Instance.GetAll());
    }

    [Fact]
    public void EnvironmentValueConverter_ValidValuesAcrossAllTypes_ConvertsAccurately()
    {
        // String
        Assert.True(EnvironmentValueConverter.TryConvertStringValue(
            "S_VAR", "hello", AutomationTypeDescriptor.String, out var strVal, out var diag));
        Assert.Null(diag);
        Assert.Equal("hello", strVal);

        // Int
        Assert.True(EnvironmentValueConverter.TryConvertStringValue(
            "I_VAR", " 42 ", AutomationTypeDescriptor.Integer, out var intVal, out diag));
        Assert.Null(diag);
        Assert.Equal(42, intVal);

        // Long
        Assert.True(EnvironmentValueConverter.TryConvertStringValue(
            "L_VAR", "9000000000", AutomationTypeDescriptor.Long, out var longVal, out diag));
        Assert.Null(diag);
        Assert.Equal(9000000000L, longVal);

        // Double
        Assert.True(EnvironmentValueConverter.TryConvertStringValue(
            "D_VAR", "3.1415", AutomationTypeDescriptor.Double, out var doubleVal, out diag));
        Assert.Null(diag);
        Assert.Equal(3.1415, (double)doubleVal!, 4);

        // Bool
        Assert.True(EnvironmentValueConverter.TryConvertStringValue(
            "B_VAR", "TRUE", AutomationTypeDescriptor.Boolean, out var boolVal, out diag));
        Assert.Null(diag);
        Assert.Equal(true, boolVal);

        // DateTime
        Assert.True(EnvironmentValueConverter.TryConvertStringValue(
            "DT_VAR", "2026-05-01T12:00:00Z", AutomationTypeDescriptor.DateTime, out var dtVal, out diag));
        Assert.Null(diag);
        var dto = Assert.IsType<DateTimeOffset>(dtVal);
        Assert.Equal(2026, dto.UtcDateTime.Year);

        // Bytes (Base64)
        string base64 = Convert.ToBase64String([10, 20, 30]);
        Assert.True(EnvironmentValueConverter.TryConvertStringValue(
            "BY_VAR", base64, AutomationTypeDescriptor.Binary, out var bytesVal, out diag));
        Assert.Null(diag);
        Assert.Equal(new byte[] { 10, 20, 30 }, Assert.IsType<byte[]>(bytesVal));

        // Guid alias
        const string guidStr = "11111111-2222-3333-4444-555555555555";
        Assert.True(EnvironmentValueConverter.TryConvertStringValue(
            "G_VAR", guidStr, AutomationTypeDescriptor.String, out var guidVal, out diag, rawDeclaredType: "guid"));
        Assert.Null(diag);
        Assert.Equal(guidStr, guidVal);

        // Collection<int> from JSON array
        var intArrayType = AutomationTypeDescriptor.CollectionOf(AutomationTypeDescriptor.Integer);
        bool arrOk = EnvironmentValueConverter.TryConvertStringValue(
            "ARR_VAR", "[10, 20, 30]", intArrayType, out var arrVal, out diag);
        Assert.True(arrOk, diag?.Message ?? "ARR_VAR conversion failed");
        Assert.Null(diag);
        var list = Assert.IsAssignableFrom<IList<object?>>(arrVal);
        Assert.Equal([10, 20, 30], list.Cast<int>().ToArray());

        // Structured type from JSON object
        var structType = AutomationTypeDescriptor.Structured("acme.svc", "config");
        Assert.True(EnvironmentValueConverter.TryConvertStringValue(
            "STRUCT_VAR", """{"host":"localhost","port":5432}""", structType, out var structVal, out diag));
        Assert.Null(diag);
        var dict = Assert.IsAssignableFrom<IDictionary<string, object?>>(structVal);
        Assert.Equal("localhost", dict["host"]);
        Assert.Equal(5432, Convert.ToInt32(dict["port"]));

        // Generic object falls back to raw string when not JSON, unless declared as 'json'
        Assert.True(EnvironmentValueConverter.TryConvertStringValue(
            "OBJ_VAR", "plain_string_value", AutomationTypeDescriptor.Object, out var objVal, out diag));
        Assert.Equal("plain_string_value", objVal);

        Assert.False(EnvironmentValueConverter.TryConvertStringValue(
            "JSON_VAR", "not_valid_json{{{", AutomationTypeDescriptor.Object, out _, out diag, rawDeclaredType: "json"));
        Assert.NotNull(diag);
        Assert.Equal(VariableDiagnosticCodes.EnvironmentValueConversionFailed, diag!.Code);
    }

    [Fact]
    public void EnvironmentValueConverter_MissingEmptyAndInvalidValues_EmitsVAR008AndVAR009WithoutExposingRawValue()
    {
        const string sensitiveRawValue = "SENSITIVE_TOKEN_ABC_987654321";

        // Missing required environment variable -> VAR008
        Assert.False(EnvironmentValueConverter.TryConvertStringValue(
            "REQUIRED_ENV",
            null,
            AutomationTypeDescriptor.String,
            out _,
            out var missingDiag,
            isRequired: true));
        Assert.NotNull(missingDiag);
        Assert.Equal(VariableDiagnosticCodes.MissingRequiredEnvironmentVariable, missingDiag!.Code);

        // Empty string on required string environment variable -> VAR008
        Assert.False(EnvironmentValueConverter.TryConvertStringValue(
            "REQUIRED_ENV",
            "",
            AutomationTypeDescriptor.String,
            out _,
            out var emptyReqDiag,
            isRequired: true));
        Assert.NotNull(emptyReqDiag);
        Assert.Equal(VariableDiagnosticCodes.MissingRequiredEnvironmentVariable, emptyReqDiag!.Code);

        // Whitespace on non-string type -> VAR009
        Assert.False(EnvironmentValueConverter.TryConvertStringValue(
            "PORT_ENV",
            "   ",
            AutomationTypeDescriptor.Integer,
            out _,
            out var wsIntDiag));
        Assert.NotNull(wsIntDiag);
        Assert.Equal(VariableDiagnosticCodes.EnvironmentValueConversionFailed, wsIntDiag!.Code);

        // Invalid conversion on int -> VAR009 and MUST NOT leak sensitiveRawValue in diagnostic message
        Assert.False(EnvironmentValueConverter.TryConvertStringValue(
            "PORT_ENV",
            sensitiveRawValue,
            AutomationTypeDescriptor.Integer,
            out _,
            out var convDiag));
        Assert.NotNull(convDiag);
        Assert.Equal(VariableDiagnosticCodes.EnvironmentValueConversionFailed, convDiag!.Code);
        Assert.DoesNotContain(sensitiveRawValue, convDiag.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void StoreInitialization_EnvironmentBindingsAndInlineSyntax_ResolvesAndValidates()
    {
        var provider = new DictionaryEnvironmentVariableProvider(
        [
            new KeyValuePair<string, string?>("SERVICE_HOST", "api.automaui.tech"),
            new KeyValuePair<string, string?>("MAX_WORKERS", "8"),
            new KeyValuePair<string, string?>("ENABLE_METRICS", "true")
        ]);

        var envDeclarations = new List<AutomationEnvironmentVariableDeclaration>
        {
            new() { Name = "SERVICE_HOST", Type = "string", Required = true },
            new() { Name = "MAX_WORKERS", Type = "int", Required = true },
            new() { Name = "ENABLE_METRICS", Type = "bool", Required = false, DefaultValue = "false" },
            new() { Name = "FALLBACK_PORT", Type = "int", Required = false, DefaultValue = "9090" }
        };

        var varDeclarations = new List<AutomationVariableDeclaration>
        {
            new() { Name = "HostUrl", Type = "string", EnvironmentVariable = "SERVICE_HOST", Required = true, ReadOnly = true },
            new() { Name = "WorkerCount", Type = "int", DefaultValue = "$env:MAX_WORKERS", Required = true },
            new() { Name = "MetricsEnabled", Type = "bool", DefaultValue = "${env:ENABLE_METRICS}" },
            new() { Name = "ServicePort", Type = "int", EnvironmentVariable = "FALLBACK_PORT" },
            new() { Name = "UnsetWithVarDefault", Type = "string", EnvironmentVariable = "MISSING_OPTIONAL_ENV", DefaultValue = "local-default" }
        };

        var store = new AutomationVariableStore();
        var envResult = store.InitializeEnvironment(envDeclarations, provider);
        Assert.True(envResult.IsValid);

        var varResult = store.InitializeVariables(varDeclarations, VariableScope.Package, provider);
        Assert.True(varResult.IsValid);

        Assert.Equal("api.automaui.tech", store.Get<string>("HostUrl"));
        Assert.Equal(8, store.Get<int>("WorkerCount"));
        Assert.True(store.Get<bool>("MetricsEnabled"));
        Assert.Equal(9090, store.Get<int>("ServicePort"));
        Assert.Equal("local-default", store.Get<string>("UnsetWithVarDefault"));

        // Verify that serializing varDeclarations NEVER persists the resolved runtime values ("api.automaui.tech", 8, etc.)
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "com.automaui.env.isolation",
            Name = "Env Isolation",
            Version = "1.0.0",
            Environment = envDeclarations,
            Variables = varDeclarations
        };

        string serializedJson = AutomationManifestSerializer.Serialize(manifest);
        Assert.DoesNotContain("api.automaui.tech", serializedJson, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ValidateVariableDeclarations_MalformedAndUndeclaredEnvReferences_EmitsVAR007AndVAR009()
    {
        var envDecls = new List<AutomationEnvironmentVariableDeclaration>
        {
            new() { Name = "DECLARED_INT_ENV", Type = "int", DefaultValue = "not_a_number" },
            new() { Name = "VALID_ENV", Type = "string", DefaultValue = "ok" }
        };

        var envValidation = AutomationVariableValidator.ValidateEnvironmentDeclarations(envDecls);
        Assert.False(envValidation.IsValid);
        Assert.Contains(envValidation.Diagnostics, d => d.Code == VariableDiagnosticCodes.EnvironmentValueConversionFailed);

        var varDecls = new List<AutomationVariableDeclaration>
        {
            new() { Name = "BadInlineEnv", Type = "string", DefaultValue = "$env:123-invalid!" },
            new() { Name = "EmptyEnvProp", Type = "string", EnvironmentVariable = "   " },
            new() { Name = "UndeclaredEnv", Type = "string", EnvironmentVariable = "UNDECLARED_HOST_ENV" }
        };

        var varValidation = AutomationVariableValidator.ValidateVariableDeclarations(
            varDecls,
            new VariableValidationOptions
            {
                DeclaredEnvironmentVariables = envDecls,
                RequireDeclaredEnvironmentVariables = true
            });

        Assert.False(varValidation.IsValid);
        Assert.Equal(3, varValidation.Diagnostics.Count(d => d.Code == VariableDiagnosticCodes.InvalidEnvironmentVariableReference));
    }
}

