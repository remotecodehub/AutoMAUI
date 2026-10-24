using System.Text.Json;
using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Contract for deterministic, side-effect-free validation of <see cref="AutomationGraphDocument"/> instances.
/// </summary>
public interface IAutomationGraphValidator
{
    /// <summary>
    /// Validates a deserialized <see cref="AutomationGraphDocument"/> model.
    /// </summary>
    /// <param name="graph">The graph document to validate.</param>
    /// <param name="options">Optional validation configuration.</param>
    /// <returns>A <see cref="PackageValidationResult"/> containing any diagnostics produced.</returns>
    PackageValidationResult Validate(AutomationGraphDocument graph, GraphValidationOptions? options = null);

    /// <summary>
    /// Parses and validates a JSON string as an <see cref="AutomationGraphDocument"/>.
    /// </summary>
    /// <param name="graphJsonText">The raw JSON text to parse and validate.</param>
    /// <param name="options">Optional validation configuration.</param>
    /// <returns>A <see cref="PackageValidationResult"/> containing any diagnostics produced.</returns>
    PackageValidationResult Validate(string graphJsonText, GraphValidationOptions? options = null);

    /// <summary>
    /// Validates an already-parsed <see cref="JsonDocument"/>.
    /// </summary>
    /// <param name="document">The parsed JSON document to validate.</param>
    /// <param name="options">Optional validation configuration.</param>
    /// <returns>A <see cref="PackageValidationResult"/> containing any diagnostics produced.</returns>
    PackageValidationResult Validate(JsonDocument document, GraphValidationOptions? options = null);
}

