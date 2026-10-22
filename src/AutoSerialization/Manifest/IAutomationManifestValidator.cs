using System.Text.Json;
using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Validates automation manifests (index.json) according to the v0 format contract without executing scripts or resolving packages.
/// </summary>
public interface IAutomationManifestValidator
{
    /// <summary>
    /// Validates an in-memory automation manifest model.
    /// </summary>
    PackageValidationResult Validate(
        AutomationManifest manifest,
        ManifestValidationOptions? options = null);

    /// <summary>
    /// Validates an automation manifest from raw JSON string content.
    /// </summary>
    PackageValidationResult Validate(
        string indexJsonText,
        ManifestValidationOptions? options = null);

    /// <summary>
    /// Validates an automation manifest from a parsed JSON document.
    /// </summary>
    PackageValidationResult Validate(
        JsonDocument document,
        ManifestValidationOptions? options = null);
}

