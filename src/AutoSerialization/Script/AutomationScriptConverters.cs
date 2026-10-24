using System.Text.Json;
using System.Text.Json.Serialization;

namespace AutoSerialization;

internal static class AutomationScriptConverters
{
    public static readonly JsonSerializerOptions DefaultOptions = CreateOptions();

    public static JsonSerializerOptions CreateOptions(bool indented = true)
    {
        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = indented,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        options.Converters.Add(new ScriptParameterValueConverter());
        options.Converters.Add(new ScriptServiceReferenceConverter());
        options.Converters.Add(new ScriptOutputDeclarationListConverter());
        options.Converters.Add(new ScriptOutputDeclarationConverter());

        return options;
    }
}

internal sealed class ScriptParameterValueConverter : JsonConverter<ScriptParameterValue>
{
    public override ScriptParameterValue? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return ScriptParameterValue.FromLiteral(null);
        }

        if (reader.TokenType == JsonTokenType.String)
        {
            return ScriptParameterValue.FromLiteral(reader.GetString());
        }

        if (reader.TokenType is JsonTokenType.True or JsonTokenType.False)
        {
            return ScriptParameterValue.FromLiteral(reader.GetBoolean());
        }

        if (reader.TokenType == JsonTokenType.Number)
        {
            if (reader.TryGetInt64(out long l))
            {
                return ScriptParameterValue.FromLiteral(l);
            }
            if (reader.TryGetDouble(out double d))
            {
                return ScriptParameterValue.FromLiteral(d);
            }
            return ScriptParameterValue.FromLiteral(reader.GetDecimal());
        }

        if (reader.TokenType == JsonTokenType.StartObject)
        {
            using var doc = JsonDocument.ParseValue(ref reader);
            var root = doc.RootElement;

            // Check if this object is a structured reference
            if (root.TryGetProperty("nodeId", out var np) || root.TryGetProperty("node", out np))
            {
                string nodeId = np.GetString() ?? string.Empty;
                string? output = null;
                if (root.TryGetProperty("output", out var op))
                {
                    output = op.GetString();
                }
                return ScriptParameterValue.FromNodeOutput(nodeId, output);
            }

            if (root.TryGetProperty("variable", out var vp) && vp.ValueKind == JsonValueKind.String)
            {
                return ScriptParameterValue.FromVariable(vp.GetString() ?? string.Empty);
            }

            if (root.TryGetProperty("secret", out var sp) && sp.ValueKind == JsonValueKind.String)
            {
                return ScriptParameterValue.FromSecret(sp.GetString() ?? string.Empty);
            }

            if (root.TryGetProperty("asset", out var ap) && ap.ValueKind == JsonValueKind.String)
            {
                return ScriptParameterValue.FromAsset(ap.GetString() ?? string.Empty);
            }

            if (root.TryGetProperty("expression", out var ep) && ep.ValueKind == JsonValueKind.String)
            {
                return ScriptParameterValue.FromExpression(ep.GetString() ?? string.Empty);
            }

            if (root.TryGetProperty("value", out var valProp))
            {
                return ScriptParameterValue.FromLiteral(ExtractJsonValue(valProp));
            }

            // Fallback: deserialize root as raw object/dict
            return ScriptParameterValue.FromLiteral(ExtractJsonValue(root));
        }

        if (reader.TokenType == JsonTokenType.StartArray)
        {
            using var doc = JsonDocument.ParseValue(ref reader);
            return ScriptParameterValue.FromLiteral(ExtractJsonValue(doc.RootElement));
        }

        throw new JsonException($"Unsupported token '{reader.TokenType}' for ScriptParameterValue.");
    }

    public override void Write(Utf8JsonWriter writer, ScriptParameterValue value, JsonSerializerOptions options)
    {
        if (value.IsNodeOutputReference)
        {
            writer.WriteStartObject();
            writer.WriteString("nodeId", value.NodeId);
            if (!string.IsNullOrEmpty(value.Output))
            {
                writer.WriteString("output", value.Output);
            }
            writer.WriteEndObject();
        }
        else if (value.IsVariableReference)
        {
            writer.WriteStartObject();
            writer.WriteString("variable", value.Variable);
            writer.WriteEndObject();
        }
        else if (value.IsSecretReference)
        {
            writer.WriteStartObject();
            writer.WriteString("secret", value.Secret);
            writer.WriteEndObject();
        }
        else if (value.IsAssetReference)
        {
            writer.WriteStartObject();
            writer.WriteString("asset", value.Asset);
            writer.WriteEndObject();
        }
        else if (value.IsExpression)
        {
            writer.WriteStartObject();
            writer.WriteString("expression", value.Expression);
            writer.WriteEndObject();
        }
        else
        {
            WriteLiteralValue(writer, value.Value, options);
        }
    }

    private static void WriteLiteralValue(Utf8JsonWriter writer, object? val, JsonSerializerOptions options)
    {
        if (val == null)
        {
            writer.WriteNullValue();
        }
        else if (val is string s)
        {
            writer.WriteStringValue(s);
        }
        else if (val is bool b)
        {
            writer.WriteBooleanValue(b);
        }
        else if (val is int i)
        {
            writer.WriteNumberValue(i);
        }
        else if (val is long l)
        {
            writer.WriteNumberValue(l);
        }
        else if (val is double d)
        {
            writer.WriteNumberValue(d);
        }
        else if (val is float f)
        {
            writer.WriteNumberValue(f);
        }
        else if (val is decimal dec)
        {
            writer.WriteNumberValue(dec);
        }
        else if (val is JsonElement je)
        {
            je.WriteTo(writer);
        }
        else
        {
            JsonSerializer.Serialize(writer, val, val.GetType(), options);
        }
    }

    private static object? ExtractJsonValue(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Null:
            case JsonValueKind.Undefined:
                return null;
            case JsonValueKind.True:
                return true;
            case JsonValueKind.False:
                return false;
            case JsonValueKind.String:
                return element.GetString();
            case JsonValueKind.Number:
                if (element.TryGetInt64(out long l)) return l;
                return element.GetDouble();
            case JsonValueKind.Array:
                var list = new List<object?>();
                foreach (var item in element.EnumerateArray())
                {
                    list.Add(ExtractJsonValue(item));
                }
                return list;
            case JsonValueKind.Object:
                var dict = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                foreach (var prop in element.EnumerateObject())
                {
                    dict[prop.Name] = ExtractJsonValue(prop.Value);
                }
                return dict;
            default:
                return element.Clone();
        }
    }
}

internal sealed class ScriptServiceReferenceConverter : JsonConverter<ScriptServiceReference>
{
    public override ScriptServiceReference? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return null;
        }

        if (reader.TokenType == JsonTokenType.String)
        {
            string str = reader.GetString() ?? string.Empty;
            int slashIndex = str.IndexOf('/');
            if (slashIndex > 0)
            {
                return new ScriptServiceReference(str[..slashIndex], str[(slashIndex + 1)..]);
            }

            int lastDot = str.LastIndexOf('.');
            if (lastDot > 0)
            {
                return new ScriptServiceReference(str[..lastDot], str[(lastDot + 1)..]);
            }

            return new ScriptServiceReference(str, string.Empty);
        }

        if (reader.TokenType == JsonTokenType.StartObject)
        {
            using var doc = JsonDocument.ParseValue(ref reader);
            var root = doc.RootElement;

            string serviceId = string.Empty;
            string actionId = string.Empty;
            string? capabilityId = null;

            if (root.TryGetProperty("serviceId", out var sp) && sp.ValueKind == JsonValueKind.String)
            {
                serviceId = sp.GetString() ?? string.Empty;
            }
            else if (root.TryGetProperty("service", out var s2) && s2.ValueKind == JsonValueKind.String)
            {
                serviceId = s2.GetString() ?? string.Empty;
            }

            if (root.TryGetProperty("actionId", out var ap) && ap.ValueKind == JsonValueKind.String)
            {
                actionId = ap.GetString() ?? string.Empty;
            }
            else if (root.TryGetProperty("action", out var a2) && a2.ValueKind == JsonValueKind.String)
            {
                actionId = a2.GetString() ?? string.Empty;
            }

            if (root.TryGetProperty("capabilityId", out var cp) && cp.ValueKind == JsonValueKind.String)
            {
                capabilityId = cp.GetString();
            }
            else if (root.TryGetProperty("capability", out var c2) && c2.ValueKind == JsonValueKind.String)
            {
                capabilityId = c2.GetString();
            }

            return new ScriptServiceReference(serviceId, actionId, capabilityId);
        }

        throw new JsonException($"Expected string or object for ScriptServiceReference, but found {reader.TokenType}.");
    }

    public override void Write(Utf8JsonWriter writer, ScriptServiceReference value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteString("serviceId", value.ServiceId);
        writer.WriteString("actionId", value.ActionId);
        if (!string.IsNullOrEmpty(value.CapabilityId))
        {
            writer.WriteString("capabilityId", value.CapabilityId);
        }
        writer.WriteEndObject();
    }
}

internal sealed class ScriptOutputDeclarationConverter : JsonConverter<ScriptOutputDeclaration>
{
    public override ScriptOutputDeclaration? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return null;
        }

        if (reader.TokenType == JsonTokenType.String)
        {
            return new ScriptOutputDeclaration(reader.GetString() ?? string.Empty);
        }

        if (reader.TokenType == JsonTokenType.StartObject)
        {
            using var doc = JsonDocument.ParseValue(ref reader);
            var root = doc.RootElement;

            string name = string.Empty;
            string? type = null;
            string? assignToVariable = null;
            string? description = null;

            if (root.TryGetProperty("name", out var np) && np.ValueKind == JsonValueKind.String)
            {
                name = np.GetString() ?? string.Empty;
            }
            if (root.TryGetProperty("type", out var tp) && tp.ValueKind == JsonValueKind.String)
            {
                type = tp.GetString();
            }
            if (root.TryGetProperty("assignToVariable", out var ap) && ap.ValueKind == JsonValueKind.String)
            {
                assignToVariable = ap.GetString();
            }
            if (root.TryGetProperty("description", out var dp) && dp.ValueKind == JsonValueKind.String)
            {
                description = dp.GetString();
            }

            return new ScriptOutputDeclaration(name, type, assignToVariable, description);
        }

        throw new JsonException($"Expected string or object for ScriptOutputDeclaration, but found {reader.TokenType}.");
    }

    public override void Write(Utf8JsonWriter writer, ScriptOutputDeclaration value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteString("name", value.Name);
        if (!string.IsNullOrEmpty(value.Type))
        {
            writer.WriteString("type", value.Type);
        }
        if (!string.IsNullOrEmpty(value.AssignToVariable))
        {
            writer.WriteString("assignToVariable", value.AssignToVariable);
        }
        if (!string.IsNullOrEmpty(value.Description))
        {
            writer.WriteString("description", value.Description);
        }
        writer.WriteEndObject();
    }
}

internal sealed class ScriptOutputDeclarationListConverter : JsonConverter<IReadOnlyList<ScriptOutputDeclaration>>
{
    public override IReadOnlyList<ScriptOutputDeclaration>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return Array.Empty<ScriptOutputDeclaration>();
        }

        if (reader.TokenType == JsonTokenType.StartArray)
        {
            var list = new List<ScriptOutputDeclaration>();
            var itemConverter = (JsonConverter<ScriptOutputDeclaration>)options.GetConverter(typeof(ScriptOutputDeclaration));

            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.EndArray)
                {
                    return list;
                }

                var item = itemConverter.Read(ref reader, typeof(ScriptOutputDeclaration), options);
                if (item != null)
                {
                    list.Add(item);
                }
            }

            return list;
        }

        throw new JsonException($"Expected array for ScriptOutputDeclaration list, but found {reader.TokenType}.");
    }

    public override void Write(Utf8JsonWriter writer, IReadOnlyList<ScriptOutputDeclaration> value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        var itemConverter = (JsonConverter<ScriptOutputDeclaration>)options.GetConverter(typeof(ScriptOutputDeclaration));
        foreach (var item in value)
        {
            itemConverter.Write(writer, item, options);
        }
        writer.WriteEndArray();
    }
}

