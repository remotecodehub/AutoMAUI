using System.Text.Json;
using System.Text.Json.Serialization;

namespace AutoSerialization;

/// <summary>
/// Custom <see cref="JsonConverter{T}"/> for <see cref="AutomationTypeDescriptor"/> that supports both
/// compact canonical string tokens (e.g. <c>"string"</c>, <c>"int[]?"</c>) and structured JSON objects
/// (with <c>typeId</c>, <c>kind</c>, <c>isNullable</c>, <c>elementType</c>, <c>serviceId</c>, <c>typeName</c>, <c>schemaVersion</c>).
/// </summary>
public sealed class AutomationTypeDescriptorJsonConverter : JsonConverter<AutomationTypeDescriptor>
{
    /// <inheritdoc/>
    public override AutomationTypeDescriptor? Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return null;
        }

        if (reader.TokenType == JsonTokenType.String)
        {
            string? raw = reader.GetString();
            if (string.IsNullOrWhiteSpace(raw))
            {
                throw new JsonException("Type descriptor string cannot be empty or whitespace.");
            }

            if (!AutomationTypeDescriptor.TryParse(raw, out var parsed))
            {
                throw new JsonException($"Invalid or malformed type descriptor expression '{raw}'.");
            }

            return parsed;
        }

        if (reader.TokenType == JsonTokenType.StartObject)
        {
            using var doc = JsonDocument.ParseValue(ref reader);
            return ReadFromJsonObject(doc.RootElement);
        }

        throw new JsonException($"Unexpected JSON token {reader.TokenType} when reading AutomationTypeDescriptor.");
    }

    internal static AutomationTypeDescriptor ReadFromJsonObject(JsonElement root)
    {
        string? typeId = null;
        string? kindStr = null;
        bool? isNullable = null;
        AutomationTypeDescriptor? elementType = null;
        string? serviceId = null;
        string? typeName = null;
        string? schemaVersion = null;

        foreach (var prop in root.EnumerateObject())
        {
            if (prop.NameEquals("typeId") || string.Equals(prop.Name, "typeId", StringComparison.OrdinalIgnoreCase))
            {
                if (prop.Value.ValueKind != JsonValueKind.String)
                {
                    throw new JsonException("Property 'typeId' must be a string.");
                }
                typeId = prop.Value.GetString();
            }
            else if (prop.NameEquals("kind") || string.Equals(prop.Name, "kind", StringComparison.OrdinalIgnoreCase))
            {
                if (prop.Value.ValueKind != JsonValueKind.String)
                {
                    throw new JsonException("Property 'kind' must be a string.");
                }
                kindStr = prop.Value.GetString();
            }
            else if (prop.NameEquals("isNullable") || string.Equals(prop.Name, "isNullable", StringComparison.OrdinalIgnoreCase))
            {
                if (prop.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                {
                    throw new JsonException("Property 'isNullable' must be a boolean.");
                }
                isNullable = prop.Value.GetBoolean();
            }
            else if (prop.NameEquals("elementType") || string.Equals(prop.Name, "elementType", StringComparison.OrdinalIgnoreCase))
            {
                if (prop.Value.ValueKind == JsonValueKind.String)
                {
                    var elemStr = prop.Value.GetString();
                    if (string.IsNullOrWhiteSpace(elemStr) || !AutomationTypeDescriptor.TryParse(elemStr, out var parsedElem))
                    {
                        throw new JsonException($"Invalid collection elementType '{elemStr}'.");
                    }
                    elementType = parsedElem;
                }
                else if (prop.Value.ValueKind == JsonValueKind.Object)
                {
                    elementType = ReadFromJsonObject(prop.Value);
                }
                else if (prop.Value.ValueKind != JsonValueKind.Null)
                {
                    throw new JsonException("Property 'elementType' must be a string or object.");
                }
            }
            else if (prop.NameEquals("serviceId") || string.Equals(prop.Name, "serviceId", StringComparison.OrdinalIgnoreCase))
            {
                if (prop.Value.ValueKind == JsonValueKind.String)
                {
                    serviceId = prop.Value.GetString();
                }
            }
            else if (prop.NameEquals("typeName") || string.Equals(prop.Name, "typeName", StringComparison.OrdinalIgnoreCase))
            {
                if (prop.Value.ValueKind == JsonValueKind.String)
                {
                    typeName = prop.Value.GetString();
                }
            }
            else if (prop.NameEquals("schemaVersion") || string.Equals(prop.Name, "schemaVersion", StringComparison.OrdinalIgnoreCase))
            {
                if (prop.Value.ValueKind == JsonValueKind.String)
                {
                    schemaVersion = prop.Value.GetString();
                }
            }
        }

        // If kind or elementType indicates a collection
        if (string.Equals(kindStr, "collection", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(typeId, AutomationTypeIdentifiers.Collection, StringComparison.OrdinalIgnoreCase) ||
            elementType != null)
        {
            if (elementType == null)
            {
                throw new JsonException("Collection type descriptor object must specify 'elementType'.");
            }

            return new AutomationTypeDescriptor
            {
                TypeId = AutomationTypeIdentifiers.Collection,
                Kind = AutomationTypeKind.Collection,
                IsNullable = isNullable ?? false,
                ElementType = elementType
            };
        }

        // If serviceId and typeName are given without typeId, construct typeId
        if (string.IsNullOrWhiteSpace(typeId) &&
            !string.IsNullOrWhiteSpace(serviceId) &&
            !string.IsNullOrWhiteSpace(typeName))
        {
            typeId = $"{AutomationTypeIdentifiers.ServiceTypePrefix}{serviceId.Trim()}/{typeName.Trim()}";
        }

        if (string.IsNullOrWhiteSpace(typeId))
        {
            throw new JsonException("Type descriptor object is missing required 'typeId'.");
        }

        AutomationTypeKind? explicitKind = null;
        if (!string.IsNullOrWhiteSpace(kindStr))
        {
            if (Enum.TryParse<AutomationTypeKind>(kindStr, ignoreCase: true, out var parsedKind))
            {
                explicitKind = parsedKind;
            }
            else
            {
                throw new JsonException($"Unrecognized type kind '{kindStr}'.");
            }
        }

        // Try parsing typeId if it is a shorthand expression
        if (AutomationTypeDescriptor.TryParse(typeId, out var fromTypeId))
        {
            return new AutomationTypeDescriptor
            {
                TypeId = fromTypeId.TypeId,
                Kind = explicitKind ?? fromTypeId.Kind,
                IsNullable = isNullable ?? fromTypeId.IsNullable,
                ElementType = elementType ?? fromTypeId.ElementType,
                ServiceId = serviceId ?? fromTypeId.ServiceId,
                TypeName = typeName ?? fromTypeId.TypeName,
                SchemaVersion = schemaVersion ?? fromTypeId.SchemaVersion
            };
        }

        // Otherwise return descriptor preserving raw fields so validator can emit deterministic diagnostics
        return new AutomationTypeDescriptor
        {
            TypeId = typeId.Trim(),
            Kind = explicitKind ?? AutomationTypeKind.Unknown,
            IsNullable = isNullable ?? false,
            ElementType = elementType,
            ServiceId = serviceId,
            TypeName = typeName,
            SchemaVersion = schemaVersion
        };
    }

    /// <inheritdoc/>
    public override void Write(
        Utf8JsonWriter writer,
        AutomationTypeDescriptor value,
        JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(value);

        writer.WriteStartObject();
        writer.WriteString("typeId", value.TypeId);
        writer.WriteString("kind", value.Kind.ToString().ToLowerInvariant());
        writer.WriteBoolean("isNullable", value.IsNullable);

        if (value.ElementType != null)
        {
            writer.WritePropertyName("elementType");
            Write(writer, value.ElementType, options);
        }

        if (!string.IsNullOrEmpty(value.ServiceId))
        {
            writer.WriteString("serviceId", value.ServiceId);
        }

        if (!string.IsNullOrEmpty(value.TypeName))
        {
            writer.WriteString("typeName", value.TypeName);
        }

        if (!string.IsNullOrEmpty(value.SchemaVersion))
        {
            writer.WriteString("schemaVersion", value.SchemaVersion);
        }

        writer.WriteEndObject();
    }
}

/// <summary>
/// Provides deterministic JSON serialization and deserialization for <see cref="AutomationTypeDescriptor"/>
/// and <see cref="StructuredTypeDescriptor"/> instances (Issue #10).
/// </summary>
public static class AutomationTypeSerializer
{
    /// <summary>
    /// Standard serializer options for type descriptors and schemas.
    /// </summary>
    public static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip
    };

    /// <summary>
    /// Serializes an <see cref="AutomationTypeDescriptor"/> to a deterministic JSON object string.
    /// </summary>
    public static string Serialize(AutomationTypeDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        return JsonSerializer.Serialize(descriptor, SerializerOptions);
    }

    /// <summary>
    /// Serializes an <see cref="AutomationTypeDescriptor"/> as its compact canonical string token JSON (e.g. <c>"\"string[]?\""</c>).
    /// </summary>
    public static string SerializeCompact(AutomationTypeDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        return JsonSerializer.Serialize(descriptor.ToCanonicalString(), SerializerOptions);
    }

    /// <summary>
    /// Deserializes an <see cref="AutomationTypeDescriptor"/> from either a JSON object or a JSON string token.
    /// </summary>
    public static AutomationTypeDescriptor Deserialize(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        return JsonSerializer.Deserialize<AutomationTypeDescriptor>(json, SerializerOptions)
               ?? throw new JsonException("Deserialization returned null for AutomationTypeDescriptor.");
    }

    /// <summary>
    /// Serializes a <see cref="StructuredTypeDescriptor"/> to a deterministic JSON string.
    /// </summary>
    public static string SerializeStructured(StructuredTypeDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        return JsonSerializer.Serialize(descriptor, SerializerOptions);
    }

    /// <summary>
    /// Deserializes a <see cref="StructuredTypeDescriptor"/> from a JSON string.
    /// </summary>
    public static StructuredTypeDescriptor DeserializeStructured(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        return JsonSerializer.Deserialize<StructuredTypeDescriptor>(json, SerializerOptions)
               ?? throw new JsonException("Deserialization returned null for StructuredTypeDescriptor.");
    }
}

