using System.ComponentModel.DataAnnotations;

namespace AutoMAUI.Server.Application.Configuration;

/// <summary>
/// Configuration options for the restricted host-side deployment supervisor responsible for safe API container restarts.
/// The API container never mounts <c>/var/run/docker.sock</c> and never executes arbitrary shell/Docker commands.
/// </summary>
public sealed class AdminSupervisorOptions
{
    /// <summary>
    /// Configuration section name for supervisor settings.
    /// </summary>
    public const string SectionName = "AdminSupervisor";

    /// <summary>
    /// Gets or sets the narrowly scoped HTTPS/loopback URL of the host-side restart supervisor (<c>AUTOMAI_SUPERVISOR_URL</c>).
    /// </summary>
    public string? SupervisorUrl { get; set; }

    /// <summary>
    /// Gets or sets the shared authentication token used to sign/authenticate supervisor restart requests (<c>AUTOMAI_SUPERVISOR_TOKEN</c>).
    /// Never logged or exposed.
    /// </summary>
    public string? SupervisorToken { get; set; }

    /// <summary>
    /// Gets or sets the bounded timeout in seconds for supervisor restart requests.
    /// </summary>
    [Range(5, 300)]
    public int RestartTimeoutSeconds { get; set; } = 60;
}
