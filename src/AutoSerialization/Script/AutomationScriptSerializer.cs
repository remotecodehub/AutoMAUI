using System.Text.Json;
using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Provides deterministic serialization, deserialization, and JSON parsing for automation scripts.
/// </summary>
public static class AutomationScriptSerializer
{
    /// <summary>
    /// Serializes an automation script document to a UTF-8 JSON string.
    /// </summary>
    public static string Serialize(AutomationScriptDocument script, bool indented = true)
    {
        ArgumentNullException.ThrowIfNull(script);
        var options = AutomationScriptConverters.CreateOptions(indented);
        return JsonSerializer.Serialize(script, options);
    }

    /// <summary>
    /// Serializes an automation script document to a stream as UTF-8 JSON.
    /// </summary>
    public static void Serialize(Stream stream, AutomationScriptDocument script, bool indented = true)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(script);
        var options = AutomationScriptConverters.CreateOptions(indented);
        JsonSerializer.Serialize(stream, script, options);
    }

    /// <summary>
    /// Deserializes an automation script document from a JSON string.
    /// Throws <see cref="JsonException"/> if JSON is malformed.
    /// </summary>
    public static AutomationScriptDocument Deserialize(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        var options = AutomationScriptConverters.DefaultOptions;
        var script = JsonSerializer.Deserialize<AutomationScriptDocument>(json, options);
        return script ?? throw new JsonException("Deserialized script resulted in null.");
    }

    /// <summary>
    /// Deserializes an automation script document from a UTF-8 stream.
    /// Throws <see cref="JsonException"/> if JSON is malformed.
    /// </summary>
    public static AutomationScriptDocument Deserialize(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var options = AutomationScriptConverters.DefaultOptions;
        var script = JsonSerializer.Deserialize<AutomationScriptDocument>(stream, options);
        return script ?? throw new JsonException("Deserialized script resulted in null.");
    }

    /// <summary>
    /// Safely attempts to deserialize an automation script document from a JSON string without throwing exceptions.
    /// </summary>
    public static bool TryDeserialize(
        string json,
        out AutomationScriptDocument? script,
        out PackageValidationResult diagnostics,
        string sourcePath = "script.json")
    {
        script = null;
        diagnostics = new PackageValidationResult();

        if (string.IsNullOrWhiteSpace(json))
        {
            diagnostics.AddError(
                ScriptDiagnosticCodes.EmptyScriptDocument,
                "Script document is empty or whitespace.",
                sourcePath);
            return false;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                diagnostics.AddError(
                    ScriptDiagnosticCodes.InvalidScriptDocumentShape,
                    $"Script document root must be an object, but found {doc.RootElement.ValueKind}.",
                    sourcePath);
                return false;
            }

            script = Deserialize(json);
            return true;
        }
        catch (JsonException ex)
        {
            diagnostics.AddError(
                ScriptDiagnosticCodes.InvalidScriptJson,
                $"Script document contains invalid JSON: {ex.Message}",
                sourcePath);
            return false;
        }
    }

    /// <summary>
    /// Safely attempts to deserialize an automation script document from a stream without throwing exceptions.
    /// </summary>
    public static bool TryDeserialize(
        Stream stream,
        out AutomationScriptDocument? script,
        out PackageValidationResult diagnostics,
        string sourcePath = "script.json")
    {
        script = null;
        diagnostics = new PackageValidationResult();

        if (stream == null || (stream.CanSeek && stream.Length == 0))
        {
            diagnostics.AddError(
                ScriptDiagnosticCodes.EmptyScriptDocument,
                "Script document stream is empty (0 bytes).",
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
            return TryDeserialize(json, out script, out diagnostics, sourcePath);
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            diagnostics.AddError(
                ScriptDiagnosticCodes.InvalidScriptJson,
                $"Could not read script document: {ex.Message}",
                sourcePath);
            return false;
        }
    }
}

