#nullable enable

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AutoMAUI.Server.Infrastructure.Persistence.Migrations;

/// <summary>
/// EF Core migration metadata and model snapshot for <see cref="AddKaggleNotebookMetadata"/>.
/// </summary>
[DbContext(typeof(AutoMauiDbContext))]
[Migration("20261219050000_AddKaggleNotebookMetadata")]
public partial class AddKaggleNotebookMetadata
{
    /// <summary>
    /// Builds the target EF Core model snapshot for this migration.
    /// </summary>
    protected override void BuildTargetModel(ModelBuilder modelBuilder)
    {
        AutoMauiDbContextModelSnapshot.BuildCurrentModel(modelBuilder);
    }
}
