using System.ComponentModel.DataAnnotations;

namespace AutoMAUI.Server.Application.Configuration;

/// <summary>
/// Represents core host and operational settings for the AutoMAUI server.
/// </summary>
public sealed class ServerOptions
{
    /// <summary>
    /// The configuration section name bound to <see cref="ServerOptions"/>.
    /// </summary>
    public const string SectionName = "Server";

    /// <summary>
    /// Gets or sets the logical service name emitted in diagnostics and health responses.
    /// </summary>
    [Required(AllowEmptyStrings = false)]
    public string ServiceName { get; set; } = "AutoMAUI.Server";

    /// <summary>
    /// Gets or sets the graceful shutdown timeout, in seconds.
    /// </summary>
    [Range(1, 300)]
    public int ShutdownTimeoutSeconds { get; set; } = 30;

    /// <summary>
    /// Gets or sets a value indicating whether HTTP requests should be redirected to HTTPS.
    /// </summary>
    public bool EnableHttpsRedirection { get; set; }
}
