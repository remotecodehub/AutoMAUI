using System.Text.Json;
using System.Text.Json.Serialization;

namespace AutoSerialization;

internal static class AutomationManifestConverters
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

        options.Converters.Add(new AutomationEntrypointConverter());
        options.Converters.Add(new StringListOrSingleStringConverter());
        options.Converters.Add(new AutomationDependenciesConverter());
        options.Converters.Add(new AutomationVariablesConverter());
        options.Converters.Add(new AutomationSecretsConverter());
        options.Converters.Add(new AutomationEnvironmentConverter());
        options.Converters.Add(new AutomationAssetsConverter());

        return options;
    }
}

internal sealed class AutomationEntrypointConverter : JsonConverter<AutomationEntrypoint>
{
    public override AutomationEntrypoint? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return null;
        }

        if (reader.TokenType == JsonTokenType.String)
        {
            string path = reader.GetString() ?? string.Empty;
            string kind = InferKindFromPath(path);
            return new AutomationEntrypoint
            {
                Kind = kind,
                Path = path
            };
        }

        if (reader.TokenType == JsonTokenType.StartObject)
        {
            using var doc = JsonDocument.ParseValue(ref reader);
            var root = doc.RootElement;

            string kind = string.Empty;
            string path = string.Empty;
            string? id = null;
            string? description = null;

            if (root.TryGetProperty("kind", out var kp) && kp.ValueKind == JsonValueKind.String)
            {
                kind = kp.GetString() ?? string.Empty;
            }
            if (root.TryGetProperty("path", out var pp) && pp.ValueKind == JsonValueKind.String)
            {
                path = pp.GetString() ?? string.Empty;
            }
            if (root.TryGetProperty("id", out var ip) && ip.ValueKind == JsonValueKind.String)
            {
                id = ip.GetString();
            }
            if (root.TryGetProperty("description", out var dp) && dp.ValueKind == JsonValueKind.String)
            {
                description = dp.GetString();
            }

            return new AutomationEntrypoint
            {
                Kind = kind,
                Path = path,
                Id = id,
                Description = description
            };
        }

        throw new JsonException($"Expected string or object for entrypoint, but found {reader.TokenType}.");
    }

    public override void Write(Utf8JsonWriter writer, AutomationEntrypoint value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteString("kind", value.Kind);
        writer.WriteString("path", value.Path);
        if (!string.IsNullOrEmpty(value.Id))
        {
            writer.WriteString("id", value.Id);
        }
        if (!string.IsNullOrEmpty(value.Description))
        {
            writer.WriteString("description", value.Description);
        }
        writer.WriteEndObject();
    }

    private static string InferKindFromPath(string path)
    {
        if (path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            if (path.StartsWith("automation/scripts/", StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith("scripts/", StringComparison.OrdinalIgnoreCase) ||
                path.Contains("/scripts/", StringComparison.OrdinalIgnoreCase))
            {
                return "script";
            }
            return "graph";
        }
        if (path.EndsWith(".csx", StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(".py", StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(".sh", StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase))
        {
            return "script";
        }
        return "graph";
    }
}

internal sealed class StringListOrSingleStringConverter : JsonConverter<IReadOnlyList<string>>
{
    public override IReadOnlyList<string>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return Array.Empty<string>();
        }

        if (reader.TokenType == JsonTokenType.String)
        {
            string? val = reader.GetString();
            return val != null ? new[] { val } : Array.Empty<string>();
        }

        if (reader.TokenType == JsonTokenType.StartArray)
        {
            var list = new List<string>();
            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.EndArray) break;
                if (reader.TokenType == JsonTokenType.String)
                {
                    string? item = reader.GetString();
                    if (item != null) list.Add(item);
                }
            }
            return list;
        }

        throw new JsonException($"Expected string or array of strings, but found {reader.TokenType}.");
    }

    public override void Write(Utf8JsonWriter writer, IReadOnlyList<string> value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (var item in value)
        {
            writer.WriteStringValue(item);
        }
        writer.WriteEndArray();
    }
}

internal sealed class AutomationDependenciesConverter : JsonConverter<IReadOnlyList<AutomationDependency>>
{
    public override IReadOnlyList<AutomationDependency>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return Array.Empty<AutomationDependency>();
        }

        if (reader.TokenType == JsonTokenType.StartArray)
        {
            var list = new List<AutomationDependency>();
            using var doc = JsonDocument.ParseValue(ref reader);
            foreach (var elem in doc.RootElement.EnumerateArray())
            {
                if (elem.ValueKind == JsonValueKind.Object)
                {
                    string id = elem.TryGetProperty("id", out var idProp) && idProp.ValueKind == JsonValueKind.String ? idProp.GetString() ?? "" : "";
                    string ver = elem.TryGetProperty("version", out var verProp) && verProp.ValueKind == JsonValueKind.String ? verProp.GetString() ?? "" : "";
                    string? src = elem.TryGetProperty("source", out var srcProp) && srcProp.ValueKind == JsonValueKind.String ? srcProp.GetString() : null;
                    string? desc = elem.TryGetProperty("description", out var descProp) && descProp.ValueKind == JsonValueKind.String ? descProp.GetString() : null;

                    list.Add(new AutomationDependency
                    {
                        Id = id,
                        Version = ver,
                        Source = src,
                        Description = desc
                    });
                }
                else
                {
                    throw new JsonException($"Dependency item must be an object, but found {elem.ValueKind}.");
                }
            }
            return list;
        }

        if (reader.TokenType == JsonTokenType.StartObject)
        {
            var list = new List<AutomationDependency>();
            using var doc = JsonDocument.ParseValue(ref reader);
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                string id = prop.Name;
                string version = "";
                string? source = null;
                string? description = null;

                if (prop.Value.ValueKind == JsonValueKind.String)
                {
                    version = prop.Value.GetString() ?? "";
                }
                else if (prop.Value.ValueKind == JsonValueKind.Object)
                {
                    if (prop.Value.TryGetProperty("version", out var vp) && vp.ValueKind == JsonValueKind.String)
                    {
                        version = vp.GetString() ?? "";
                    }
                    if (prop.Value.TryGetProperty("source", out var sp) && sp.ValueKind == JsonValueKind.String)
                    {
                        source = sp.GetString();
                    }
                    if (prop.Value.TryGetProperty("description", out var dp) && dp.ValueKind == JsonValueKind.String)
                    {
                        description = dp.GetString();
                    }
                }
                else
                {
                    throw new JsonException($"Dependency '{id}' value must be string or object.");
                }

                list.Add(new AutomationDependency
                {
                    Id = id,
                    Version = version,
                    Source = source,
                    Description = description
                });
            }
            return list;
        }

        throw new JsonException($"Dependencies must be an array or object, but found {reader.TokenType}.");
    }

    public override void Write(Utf8JsonWriter writer, IReadOnlyList<AutomationDependency> value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (var dep in value)
        {
            writer.WriteStartObject();
            writer.WriteString("id", dep.Id);
            writer.WriteString("version", dep.Version);
            if (!string.IsNullOrEmpty(dep.Source))
            {
                writer.WriteString("source", dep.Source);
            }
            if (!string.IsNullOrEmpty(dep.Description))
            {
                writer.WriteString("description", dep.Description);
            }
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
    }
}

internal sealed class AutomationVariablesConverter : JsonConverter<IReadOnlyList<AutomationVariableDeclaration>>
{
    public override IReadOnlyList<AutomationVariableDeclaration>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return Array.Empty<AutomationVariableDeclaration>();
        }

        if (reader.TokenType == JsonTokenType.StartArray)
        {
            var list = new List<AutomationVariableDeclaration>();
            using var doc = JsonDocument.ParseValue(ref reader);
            foreach (var elem in doc.RootElement.EnumerateArray())
            {
                if (elem.ValueKind == JsonValueKind.Object)
                {
                    list.Add(ReadVariableObject(elem, null));
                }
                else
                {
                    throw new JsonException($"Variable item must be an object, but found {elem.ValueKind}.");
                }
            }
            return list;
        }

        if (reader.TokenType == JsonTokenType.StartObject)
        {
            var list = new List<AutomationVariableDeclaration>();
            using var doc = JsonDocument.ParseValue(ref reader);
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                string name = prop.Name;
                if (prop.Value.ValueKind == JsonValueKind.Object)
                {
                    list.Add(ReadVariableObject(prop.Value, name));
                }
                else
                {
                    string inferredType = InferShortFormType(prop.Value);
                    bool explicitNull = prop.Value.ValueKind == JsonValueKind.Null;
                    list.Add(new AutomationVariableDeclaration
                    {
                        Name = name,
                        Type = inferredType,
                        DefaultValue = ExtractDefaultValue(prop.Value, inferredType),
                        HasExplicitNullDefault = explicitNull
                    });
                }
            }
            return list;
        }

        throw new JsonException($"Variables must be an array or object, but found {reader.TokenType}.");
    }

    public override void Write(Utf8JsonWriter writer, IReadOnlyList<AutomationVariableDeclaration> value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (var v in value)
        {
            writer.WriteStartObject();
            writer.WriteString("name", v.Name);
            writer.WriteString("type", v.Type);
            if (!string.IsNullOrEmpty(v.Scope))
            {
                writer.WriteString("scope", v.Scope);
            }
            if (v.DefaultValue != null)
            {
                writer.WritePropertyName("defaultValue");
                JsonSerializer.Serialize(writer, v.DefaultValue, options);
            }
            else if (v.HasExplicitNullDefault)
            {
                writer.WriteNull("defaultValue");
            }
            if (!string.IsNullOrEmpty(v.EnvironmentVariable))
            {
                writer.WriteString("environmentVariable", v.EnvironmentVariable);
            }
            if (!string.IsNullOrEmpty(v.InitialExpression))
            {
                writer.WriteString("initialExpression", v.InitialExpression);
            }
            if (!string.IsNullOrEmpty(v.Description))
            {
                writer.WriteString("description", v.Description);
            }
            if (v.Required)
            {
                writer.WriteBoolean("required", v.Required);
            }
            if (v.ReadOnly)
            {
                writer.WriteBoolean("readOnly", v.ReadOnly);
            }
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
    }

    private static AutomationVariableDeclaration ReadVariableObject(JsonElement elem, string? fallbackName)
    {
        string name = elem.TryGetProperty("name", out var np) && np.ValueKind == JsonValueKind.String
            ? np.GetString() ?? ""
            : fallbackName ?? "";
        string type = elem.TryGetProperty("type", out var tp) && tp.ValueKind == JsonValueKind.String
            ? tp.GetString() ?? "string"
            : "string";
        string? scope = elem.TryGetProperty("scope", out var scp) && scp.ValueKind == JsonValueKind.String
            ? scp.GetString()
            : null;

        object? defaultValue = null;
        bool explicitNull = false;
        if (elem.TryGetProperty("defaultValue", out var dp))
        {
            explicitNull = dp.ValueKind == JsonValueKind.Null;
            defaultValue = ExtractDefaultValue(dp, type);
        }

        string? envVar = null;
        if (elem.TryGetProperty("environmentVariable", out var envp) && envp.ValueKind == JsonValueKind.String)
        {
            envVar = envp.GetString();
        }
        else if (elem.TryGetProperty("fromEnvironment", out var fenvp) && fenvp.ValueKind == JsonValueKind.String)
        {
            envVar = fenvp.GetString();
        }

        string? initExpr = null;
        if (elem.TryGetProperty("initialExpression", out var iep) && iep.ValueKind == JsonValueKind.String)
        {
            initExpr = iep.GetString();
        }
        else if (elem.TryGetProperty("expression", out var ep) && ep.ValueKind == JsonValueKind.String)
        {
            initExpr = ep.GetString();
        }

        string? desc = elem.TryGetProperty("description", out var descProp) && descProp.ValueKind == JsonValueKind.String
            ? descProp.GetString()
            : null;
        bool req = elem.TryGetProperty("required", out var reqProp) && reqProp.ValueKind == JsonValueKind.True;
        bool readOnly = elem.TryGetProperty("readOnly", out var roProp) && roProp.ValueKind == JsonValueKind.True;

        return new AutomationVariableDeclaration
        {
            Name = name,
            Type = type,
            Scope = scope,
            DefaultValue = defaultValue,
            EnvironmentVariable = envVar,
            InitialExpression = initExpr,
            Description = desc,
            Required = req,
            ReadOnly = readOnly,
            HasExplicitNullDefault = explicitNull
        };
    }

    private static string InferShortFormType(JsonElement el) => el.ValueKind switch
    {
        JsonValueKind.True or JsonValueKind.False => "bool",
        JsonValueKind.Number when el.TryGetInt32(out _) => "int",
        JsonValueKind.Number when el.TryGetInt64(out _) => "long",
        JsonValueKind.Number => "double",
        JsonValueKind.Array => "object[]",
        JsonValueKind.Object => "object",
        _ => "string"
    };

    private static object? ExtractDefaultValue(JsonElement el, string declaredType)
    {
        string coreType = declaredType.Trim().TrimEnd('?');
        return el.ValueKind switch
        {
            JsonValueKind.String => el.GetString(),
            JsonValueKind.Number when (string.Equals(coreType, "int", StringComparison.OrdinalIgnoreCase) ||
                                       string.Equals(coreType, "integer", StringComparison.OrdinalIgnoreCase)) &&
                                      el.TryGetInt32(out int i) => i,
            JsonValueKind.Number when string.Equals(coreType, "decimal", StringComparison.OrdinalIgnoreCase) &&
                                      el.TryGetDecimal(out decimal dec) => dec,
            JsonValueKind.Number when el.TryGetInt64(out long l) => l,
            JsonValueKind.Number => el.GetDouble(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Null or JsonValueKind.Undefined => null,
            JsonValueKind.Array or JsonValueKind.Object => VariableTypeHelper.UnwrapJsonElement(el),
            _ => el.GetRawText()
        };
    }
}

internal sealed class AutomationSecretsConverter : JsonConverter<IReadOnlyList<AutomationSecretDeclaration>>
{
    public override IReadOnlyList<AutomationSecretDeclaration>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return Array.Empty<AutomationSecretDeclaration>();
        }

        if (reader.TokenType == JsonTokenType.StartArray)
        {
            var list = new List<AutomationSecretDeclaration>();
            using var doc = JsonDocument.ParseValue(ref reader);
            foreach (var elem in doc.RootElement.EnumerateArray())
            {
                if (elem.ValueKind == JsonValueKind.Object)
                {
                    string name = elem.TryGetProperty("name", out var np) && np.ValueKind == JsonValueKind.String ? np.GetString() ?? "" : "";
                    string? desc = elem.TryGetProperty("description", out var dp) && dp.ValueKind == JsonValueKind.String ? dp.GetString() : null;
                    string? refKey = elem.TryGetProperty("reference", out var rp) && rp.ValueKind == JsonValueKind.String ? rp.GetString() : null;
                    bool req = true;
                    if (elem.TryGetProperty("required", out var reqProp))
                    {
                        req = reqProp.ValueKind == JsonValueKind.True;
                    }

                    list.Add(new AutomationSecretDeclaration
                    {
                        Name = name,
                        Description = desc,
                        Reference = refKey,
                        Required = req
                    });
                }
                else
                {
                    throw new JsonException($"Secret declaration item must be an object, but found {elem.ValueKind}.");
                }
            }
            return list;
        }

        if (reader.TokenType == JsonTokenType.StartObject)
        {
            var list = new List<AutomationSecretDeclaration>();
            using var doc = JsonDocument.ParseValue(ref reader);
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                string name = prop.Name;
                string? desc = null;
                string? refKey = null;
                bool req = true;

                if (prop.Value.ValueKind == JsonValueKind.Object)
                {
                    if (prop.Value.TryGetProperty("description", out var dp) && dp.ValueKind == JsonValueKind.String)
                    {
                        desc = dp.GetString();
                    }
                    if (prop.Value.TryGetProperty("reference", out var rp) && rp.ValueKind == JsonValueKind.String)
                    {
                        refKey = rp.GetString();
                    }
                    if (prop.Value.TryGetProperty("required", out var reqProp))
                    {
                        req = reqProp.ValueKind == JsonValueKind.True;
                    }
                }

                list.Add(new AutomationSecretDeclaration
                {
                    Name = name,
                    Description = desc,
                    Reference = refKey,
                    Required = req
                });
            }
            return list;
        }

        throw new JsonException($"Secrets must be an array or object, but found {reader.TokenType}.");
    }

    public override void Write(Utf8JsonWriter writer, IReadOnlyList<AutomationSecretDeclaration> value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (var s in value)
        {
            writer.WriteStartObject();
            writer.WriteString("name", s.Name);
            if (!string.IsNullOrEmpty(s.Description))
            {
                writer.WriteString("description", s.Description);
            }
            if (!string.IsNullOrEmpty(s.Reference))
            {
                writer.WriteString("reference", s.Reference);
            }
            writer.WriteBoolean("required", s.Required);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
    }
}

internal sealed class AutomationEnvironmentConverter : JsonConverter<IReadOnlyList<AutomationEnvironmentVariableDeclaration>>
{
    public override IReadOnlyList<AutomationEnvironmentVariableDeclaration>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return Array.Empty<AutomationEnvironmentVariableDeclaration>();
        }

        if (reader.TokenType == JsonTokenType.StartArray)
        {
            var list = new List<AutomationEnvironmentVariableDeclaration>();
            using var doc = JsonDocument.ParseValue(ref reader);
            foreach (var elem in doc.RootElement.EnumerateArray())
            {
                if (elem.ValueKind == JsonValueKind.Object)
                {
                    string name = elem.TryGetProperty("name", out var np) && np.ValueKind == JsonValueKind.String ? np.GetString() ?? "" : "";
                    string? type = elem.TryGetProperty("type", out var tp) && tp.ValueKind == JsonValueKind.String ? tp.GetString() : null;
                    string? desc = elem.TryGetProperty("description", out var dp) && dp.ValueKind == JsonValueKind.String ? dp.GetString() : null;
                    string? def = elem.TryGetProperty("defaultValue", out var defp) && defp.ValueKind == JsonValueKind.String ? defp.GetString() : null;
                    bool req = false;
                    if (elem.TryGetProperty("required", out var reqProp))
                    {
                        req = reqProp.ValueKind == JsonValueKind.True;
                    }

                    list.Add(new AutomationEnvironmentVariableDeclaration
                    {
                        Name = name,
                        Type = type,
                        Description = desc,
                        DefaultValue = def,
                        Required = req
                    });
                }
                else
                {
                    throw new JsonException($"Environment variable item must be an object, but found {elem.ValueKind}.");
                }
            }
            return list;
        }

        if (reader.TokenType == JsonTokenType.StartObject)
        {
            var list = new List<AutomationEnvironmentVariableDeclaration>();
            using var doc = JsonDocument.ParseValue(ref reader);
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                string name = prop.Name;
                string? type = null;
                string? desc = null;
                string? def = null;
                bool req = false;

                if (prop.Value.ValueKind == JsonValueKind.Object)
                {
                    if (prop.Value.TryGetProperty("type", out var tp) && tp.ValueKind == JsonValueKind.String)
                    {
                        type = tp.GetString();
                    }
                    if (prop.Value.TryGetProperty("description", out var dp) && dp.ValueKind == JsonValueKind.String)
                    {
                        desc = dp.GetString();
                    }
                    if (prop.Value.TryGetProperty("defaultValue", out var defp) && defp.ValueKind == JsonValueKind.String)
                    {
                        def = defp.GetString();
                    }
                    if (prop.Value.TryGetProperty("required", out var reqProp))
                    {
                        req = reqProp.ValueKind == JsonValueKind.True;
                    }
                }
                else if (prop.Value.ValueKind == JsonValueKind.String)
                {
                    def = prop.Value.GetString();
                }

                list.Add(new AutomationEnvironmentVariableDeclaration
                {
                    Name = name,
                    Type = type,
                    Description = desc,
                    DefaultValue = def,
                    Required = req
                });
            }
            return list;
        }

        throw new JsonException($"Environment variables must be an array or object, but found {reader.TokenType}.");
    }

    public override void Write(Utf8JsonWriter writer, IReadOnlyList<AutomationEnvironmentVariableDeclaration> value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (var env in value)
        {
            writer.WriteStartObject();
            writer.WriteString("name", env.Name);
            if (!string.IsNullOrEmpty(env.Type))
            {
                writer.WriteString("type", env.Type);
            }
            if (!string.IsNullOrEmpty(env.Description))
            {
                writer.WriteString("description", env.Description);
            }
            if (!string.IsNullOrEmpty(env.DefaultValue))
            {
                writer.WriteString("defaultValue", env.DefaultValue);
            }
            if (env.Required)
            {
                writer.WriteBoolean("required", env.Required);
            }
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
    }
}

internal sealed class AutomationAssetsConverter : JsonConverter<IReadOnlyList<AutomationAssetDeclaration>>
{
    public override IReadOnlyList<AutomationAssetDeclaration>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return Array.Empty<AutomationAssetDeclaration>();
        }

        if (reader.TokenType == JsonTokenType.StartArray)
        {
            var list = new List<AutomationAssetDeclaration>();
            using var doc = JsonDocument.ParseValue(ref reader);
            foreach (var elem in doc.RootElement.EnumerateArray())
            {
                if (elem.ValueKind == JsonValueKind.Object)
                {
                    string name = elem.TryGetProperty("name", out var np) && np.ValueKind == JsonValueKind.String ? np.GetString() ?? "" : "";
                    string path = elem.TryGetProperty("path", out var pp) && pp.ValueKind == JsonValueKind.String ? pp.GetString() ?? "" : "";
                    string? desc = elem.TryGetProperty("description", out var dp) && dp.ValueKind == JsonValueKind.String ? dp.GetString() : null;
                    string? ct = elem.TryGetProperty("contentType", out var cp) && cp.ValueKind == JsonValueKind.String ? cp.GetString() : null;

                    list.Add(new AutomationAssetDeclaration
                    {
                        Name = name,
                        Path = path,
                        Description = desc,
                        ContentType = ct
                    });
                }
                else
                {
                    throw new JsonException($"Asset declaration item must be an object, but found {elem.ValueKind}.");
                }
            }
            return list;
        }

        if (reader.TokenType == JsonTokenType.StartObject)
        {
            var list = new List<AutomationAssetDeclaration>();
            using var doc = JsonDocument.ParseValue(ref reader);
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                string name = prop.Name;
                string path = "";
                string? desc = null;
                string? ct = null;

                if (prop.Value.ValueKind == JsonValueKind.String)
                {
                    path = prop.Value.GetString() ?? "";
                }
                else if (prop.Value.ValueKind == JsonValueKind.Object)
                {
                    if (prop.Value.TryGetProperty("path", out var pp) && pp.ValueKind == JsonValueKind.String)
                    {
                        path = pp.GetString() ?? "";
                    }
                    if (prop.Value.TryGetProperty("description", out var dp) && dp.ValueKind == JsonValueKind.String)
                    {
                        desc = dp.GetString();
                    }
                    if (prop.Value.TryGetProperty("contentType", out var cp) && cp.ValueKind == JsonValueKind.String)
                    {
                        ct = cp.GetString();
                    }
                }

                list.Add(new AutomationAssetDeclaration
                {
                    Name = name,
                    Path = path,
                    Description = desc,
                    ContentType = ct
                });
            }
            return list;
        }

        throw new JsonException($"Assets must be an array or object, but found {reader.TokenType}.");
    }

    public override void Write(Utf8JsonWriter writer, IReadOnlyList<AutomationAssetDeclaration> value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (var a in value)
        {
            writer.WriteStartObject();
            writer.WriteString("name", a.Name);
            writer.WriteString("path", a.Path);
            if (!string.IsNullOrEmpty(a.Description))
            {
                writer.WriteString("description", a.Description);
            }
            if (!string.IsNullOrEmpty(a.ContentType))
            {
                writer.WriteString("contentType", a.ContentType);
            }
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
    }
}

