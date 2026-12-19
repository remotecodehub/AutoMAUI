using System.ComponentModel.DataAnnotations;

namespace AutoMAUI.Server.Application.Configuration;

/// <summary>
/// Represents resource bounds for the <c>data.transform</c> automation activity.
/// </summary>
public sealed class DataTransformActivityOptions
{
    /// <summary>
    /// The configuration section name bound to <see cref="DataTransformActivityOptions"/>.
    /// </summary>
    public const string SectionName = "Automation:DataTransform";

    /// <summary>
    /// Gets or sets the maximum permitted output character length produced by a transformation step.
    /// </summary>
    [Range(1, 65_536)]
    public int MaxOutputLength { get; set; } = 4_096;
}
