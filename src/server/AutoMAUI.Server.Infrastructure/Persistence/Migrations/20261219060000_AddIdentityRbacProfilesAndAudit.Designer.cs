#nullable enable

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AutoMAUI.Server.Infrastructure.Persistence.Migrations;

/// <summary>
/// EF Core migration metadata and model snapshot for <see cref="AddIdentityRbacProfilesAndAudit"/>.
/// </summary>
[DbContext(typeof(AutoMauiDbContext))]
[Migration("20261219060000_AddIdentityRbacProfilesAndAudit")]
public partial class AddIdentityRbacProfilesAndAudit
{
    /// <summary>
    /// Builds the target EF Core model snapshot for this migration.
    /// </summary>
    protected override void BuildTargetModel(ModelBuilder modelBuilder)
    {
        AutoMauiDbContextModelSnapshot.BuildCurrentModel(modelBuilder);
    }
}
