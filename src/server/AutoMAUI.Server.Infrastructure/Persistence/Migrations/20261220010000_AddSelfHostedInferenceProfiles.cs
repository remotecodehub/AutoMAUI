using Microsoft.EntityFrameworkCore.Migrations;

namespace AutoMAUI.Server.Infrastructure.Persistence.Migrations;

/// <summary>
/// Additive migration creating the <c>SelfHostedInferenceProfiles</c> table for storing non-secret
/// self-hosted OpenAI-compatible inference profile metadata and encrypted secret references.
/// </summary>
public partial class AddSelfHostedInferenceProfiles : Migration
{
    /// <summary>Creates the <c>SelfHostedInferenceProfiles</c> table and indexes.</summary>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "SelfHostedInferenceProfiles",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                NormalizedName = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                BackendKind = table.Column<int>(type: "INTEGER", nullable: false),
                BaseUrl = table.Column<string>(type: "TEXT", maxLength: 512, nullable: false),
                AllowPrivateNetwork = table.Column<bool>(type: "INTEGER", nullable: false),
                RequiresApiKey = table.Column<bool>(type: "INTEGER", nullable: false),
                SecretReference = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                DiscoveredModelId = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                Status = table.Column<int>(type: "INTEGER", nullable: false),
                IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                LastValidatedAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
                LastHealthCheckAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
                LastErrorCode = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                LastErrorMessage = table.Column<string>(type: "TEXT", maxLength: 1024, nullable: true),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                UpdatedAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SelfHostedInferenceProfiles", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_SelfHostedInferenceProfiles_NormalizedName",
            table: "SelfHostedInferenceProfiles",
            column: "NormalizedName",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_SelfHostedInferenceProfiles_IsActive",
            table: "SelfHostedInferenceProfiles",
            column: "IsActive");
    }

    /// <summary>Drops the <c>SelfHostedInferenceProfiles</c> table.</summary>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "SelfHostedInferenceProfiles");
    }
}
