using System.ComponentModel.DataAnnotations;

namespace AutoMAUI.Server.Application.Configuration;

/// <summary>
/// Represents duration bounds for the <c>delay</c> automation activity.
/// </summary>
public sealed class DelayActivityOptions
{
    /// <summary>
    /// The configuration section name bound to <see cref="DelayActivityOptions"/>.
    /// </summary>
    public const string SectionName = "Automation:Delay";

    /// <summary>
    /// Gets or sets the minimum permitted delay duration in milliseconds.
    /// </summary>
    [Range(0, 3_600_000)]
    public int MinDurationMilliseconds { get; set; }

    /// <summary>
    /// Gets or sets the maximum permitted delay duration in milliseconds.
    /// </summary>
    [Range(1, 3_600_000)]
    public int MaxDurationMilliseconds { get; set; } = 30_000;
}
