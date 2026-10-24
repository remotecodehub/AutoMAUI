using System.Reflection;

namespace AutoSerialization;

/// <summary>
/// Provides access to the official JSON schema for AutoMAUI automation manifests (index.json).
/// </summary>
public static class AutomationManifestSchema
{
    /// <summary>
    /// Canonical URI for the AutoMAUI automation manifest format version 0.1 schema.
    /// </summary>
    public const string SchemaUri = "https://automaui.tech/schemas/v0.1/index.json";

    private static string? _cachedSchemaJson;

    /// <summary>
    /// Retrieves the JSON schema definition as a UTF-8 string.
    /// </summary>
    public static string GetSchemaJson()
    {
        if (_cachedSchemaJson != null)
        {
            return _cachedSchemaJson;
        }

        var assembly = typeof(AutomationManifestSchema).Assembly;
        var resourceName = "AutoSerialization.Schemas.index.schema.v0.1.json";

        using var stream = assembly.GetManifestResourceStream(resourceName);
        if (stream != null)
        {
            using var reader = new StreamReader(stream);
            _cachedSchemaJson = reader.ReadToEnd();
            return _cachedSchemaJson;
        }

        // Fallback: load from filesystem if running locally/tests
        string localPath = Path.Combine(AppContext.BaseDirectory, "Schemas", "index.schema.v0.1.json");
        if (File.Exists(localPath))
        {
            _cachedSchemaJson = File.ReadAllText(localPath);
            return _cachedSchemaJson;
        }

        throw new InvalidOperationException($"Could not locate manifest schema resource '{resourceName}'.");
    }
}

