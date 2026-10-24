using System.Text.Json;
using System.Text.Json.Serialization;

namespace AutoSerialization;

/// <summary>
/// Provides deterministic JSON serialization and deserialization for <see cref="AutomationGraphDocument"/> instances.
/// </summary>
/// <remarks>
/// <para>
/// The serializer uses <see cref="System.Text.Json"/> with camelCase naming (matching the JSON schema conventions),
/// null-ignoring, and indented output for Git-diff readability. It does not execute any code, load assemblies,
/// restore NuGet packages, or access secrets.
/// </para>
/// <para>
/// Serialization is deterministic: identical model instances produce identical JSON, making the output
/// safe for source control and binary comparison.
/// </para>
/// </remarks>
public static class AutomationGraphSerializer
{
    /// <summary>
    /// Default serialization options. CamelCase property naming, no null values in output,
    /// enumerated values as strings, and indented for readability.
    /// </summary>
    public static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
    };

    /// <summary>
    /// Deserializes a JSON string into an <see cref="AutomationGraphDocument"/>.
    /// </summary>
    /// <param name="json">The JSON text to deserialize.</param>
    /// <returns>The deserialized graph document. Never returns null.</returns>
    /// <exception cref="JsonException">Thrown when the JSON is malformed or cannot be deserialized.</exception>
    public static AutomationGraphDocument Deserialize(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        return JsonSerializer.Deserialize<AutomationGraphDocument>(json, SerializerOptions)
               ?? throw new JsonException("Deserialization returned null for automation graph document.");
    }

    /// <summary>
    /// Serializes an <see cref="AutomationGraphDocument"/> to a JSON string.
    /// </summary>
    /// <param name="document">The graph document to serialize.</param>
    /// <returns>The serialized JSON string.</returns>
    public static string Serialize(AutomationGraphDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return JsonSerializer.Serialize(document, SerializerOptions);
    }
}

