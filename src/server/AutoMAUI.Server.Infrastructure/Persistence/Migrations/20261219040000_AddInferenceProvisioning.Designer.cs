#nullable enable

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AutoMAUI.Server.Infrastructure.Persistence.Migrations;

/// <summary>
/// EF Core migration metadata and model snapshot for <see cref="AddInferenceProvisioning"/>.
/// </summary>
[DbContext(typeof(AutoMauiDbContext))]
[Migration("20261219040000_AddInferenceProvisioning")]
public partial class AddInferenceProvisioning
{
    /// <summary>
    /// Builds the target EF Core model snapshot for this migration.
    /// </summary>
    protected override void BuildTargetModel(ModelBuilder modelBuilder)
    {
        AutoMauiDbContextModelSnapshot.BuildCurrentModel(modelBuilder);
    }
}
