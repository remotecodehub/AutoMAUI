#nullable enable

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AutoMAUI.Server.Infrastructure.Persistence.Migrations;

/// <summary>EF Core migration metadata for <see cref="AddSelfHostedInferenceProfiles"/>.</summary>
[DbContext(typeof(AutoMauiDbContext))]
[Migration("20261220010000_AddSelfHostedInferenceProfiles")]
public partial class AddSelfHostedInferenceProfiles
{
    /// <summary>Builds the target EF Core model snapshot.</summary>
    protected override void BuildTargetModel(ModelBuilder modelBuilder)
    {
        AutoMauiDbContextModelSnapshot.BuildCurrentModel(modelBuilder);
    }
}
