#nullable enable

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AutoMAUI.Server.Infrastructure.Persistence.Migrations;

/// <summary>
/// EF Core migration metadata and model snapshot for <see cref="AddCustomActionManifestRegistry"/>.
/// </summary>
[DbContext(typeof(AutoMauiDbContext))]
[Migration("20261219030000_AddCustomActionManifestRegistry")]
public partial class AddCustomActionManifestRegistry
{
    /// <summary>
    /// Builds the target EF Core model snapshot for this migration.
    /// </summary>
    /// <param name="modelBuilder">The EF Core model builder.</param>
    protected override void BuildTargetModel(ModelBuilder modelBuilder)
    {
        AutoMauiDbContextModelSnapshot.BuildCurrentModel(modelBuilder);
    }
}
