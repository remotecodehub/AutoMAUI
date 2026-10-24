using System.Text.Json;
using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Defines semantic, structural, and control-flow validation for automation scripts.
/// </summary>
public interface IAutomationScriptValidator
{
    /// <summary>
    /// Validates an in-memory script document.
    /// </summary>
    PackageValidationResult Validate(AutomationScriptDocument script, ScriptValidationOptions? options = null);

    /// <summary>
    /// Validates a raw script JSON string.
    /// </summary>
    PackageValidationResult Validate(string scriptJsonText, ScriptValidationOptions? options = null);

    /// <summary>
    /// Validates a parsed JSON document.
    /// </summary>
    PackageValidationResult Validate(JsonDocument document, ScriptValidationOptions? options = null);
}

