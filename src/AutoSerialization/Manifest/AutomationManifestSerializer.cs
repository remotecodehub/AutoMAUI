using System.Text.Json;
using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Provides serialization, deserialization, and JSON parsing for automation manifests (index.json).
/// </summary>
public static class AutomationManifestSerializer
{
    /// <summary>
    /// Serializes an automation manifest to a UTF-8 JSON string.
    /// </summary>
    public static string Serialize(AutomationManifest manifest, bool indented = true)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        var options = AutomationManifestConverters.CreateOptions(indented);
        return JsonSerializer.Serialize(manifest, options);
    }

    /// <summary>
    /// Serializes an automation manifest to a stream as UTF-8 JSON.
    /// </summary>
    public static void Serialize(Stream stream, AutomationManifest manifest, bool indented = true)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(manifest);
        var options = AutomationManifestConverters.CreateOptions(indented);
        JsonSerializer.Serialize(stream, manifest, options);
    }

    /// <summary>
    /// Deserializes an automation manifest from a JSON string.
    /// Throws <see cref="JsonException"/> if JSON is malformed.
    /// </summary>
    public static AutomationManifest Deserialize(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        var options = AutomationManifestConverters.DefaultOptions;
        var manifest = JsonSerializer.Deserialize<AutomationManifest>(json, options);
        return manifest ?? throw new JsonException("Deserialized manifest resulted in null.");
    }

    /// <summary>
    /// Deserializes an automation manifest from a UTF-8 stream.
    /// Throws <see cref="JsonException"/> if JSON is malformed.
    /// </summary>
    public static AutomationManifest Deserialize(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var options = AutomationManifestConverters.DefaultOptions;
        var manifest = JsonSerializer.Deserialize<AutomationManifest>(stream, options);
        return manifest ?? throw new JsonException("Deserialized manifest resulted in null.");
    }

    /// <summary>
    /// Safely attempts to deserialize an automation manifest from a JSON string without throwing exceptions.
    /// </summary>
    public static bool TryDeserialize(
        string json,
        out AutomationManifest? manifest,
        out PackageValidationResult diagnostics,
        string sourcePath = "index.json")
    {
        manifest = null;
        diagnostics = new PackageValidationResult();

        if (string.IsNullOrWhiteSpace(json))
        {
            diagnostics.AddError(
                DiagnosticCodes.InvalidIndexJson,
                "Root manifest 'index.json' is empty or whitespace.",
                sourcePath);
            return false;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                diagnostics.AddError(
                    DiagnosticCodes.InvalidIndexJsonShape,
                    $"Root manifest 'index.json' must be an object, but found {doc.RootElement.ValueKind}.",
                    sourcePath);
                return false;
            }

            manifest = Deserialize(json);
            return true;
        }
        catch (JsonException ex)
        {
            diagnostics.AddError(
                DiagnosticCodes.InvalidIndexJson,
                $"Root manifest 'index.json' contains invalid JSON: {ex.Message}",
                sourcePath);
            return false;
        }
    }

    /// <summary>
    /// Safely attempts to deserialize an automation manifest from a stream without throwing exceptions.
    /// </summary>
    public static bool TryDeserialize(
        Stream stream,
        out AutomationManifest? manifest,
        out PackageValidationResult diagnostics,
        string sourcePath = "index.json")
    {
        manifest = null;
        diagnostics = new PackageValidationResult();

        if (stream == null || (stream.CanSeek && stream.Length == 0))
        {
            diagnostics.AddError(
                DiagnosticCodes.InvalidIndexJson,
                "Root manifest 'index.json' stream is empty (0 bytes).",
                sourcePath);
            return false;
        }

        try
        {
            using var reader = new StreamReader(stream, leaveOpen: true);
            string json = reader.ReadToEnd();
            if (stream.CanSeek)
            {
                stream.Position = 0;
            }
            return TryDeserialize(json, out manifest, out diagnostics, sourcePath);
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            diagnostics.AddError(
                DiagnosticCodes.InvalidIndexJson,
                $"Could not read root manifest 'index.json': {ex.Message}",
                sourcePath);
            return false;
        }
    }
}

