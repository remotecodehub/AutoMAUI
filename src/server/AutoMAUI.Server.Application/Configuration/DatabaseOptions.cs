using System.ComponentModel.DataAnnotations;

namespace AutoMAUI.Server.Application.Configuration;

/// <summary>
/// Represents persistence settings for the AutoMAUI server database.
/// </summary>
public sealed class DatabaseOptions
{
    /// <summary>
    /// The configuration section name bound to <see cref="DatabaseOptions"/>.
    /// </summary>
    public const string SectionName = "Database";

    /// <summary>
    /// Gets or sets the database connection string.
    /// </summary>
    [Required(AllowEmptyStrings = false)]
    public string ConnectionString { get; set; } = "Data Source=automaui.db";

    /// <summary>
    /// Gets or sets a value indicating whether non-destructive pending migrations should be applied at host startup.
    /// </summary>
    public bool AutoMigrateOnStartup { get; set; } = true;
}
