using Microsoft.EntityFrameworkCore.Migrations;

namespace AutoMAUI.Server.Infrastructure.Persistence.Migrations;

/// <summary>
/// Additive migration introducing tables, foreign keys, unique constraints, and indexes for the Stage 08
/// custom action manifest registry, immutable version history, action lookup index, and lifecycle audit trail.
/// </summary>
public partial class AddCustomActionManifestRegistry : Migration
{
    /// <summary>
    /// Creates the custom action manifest registry tables and indexes.
    /// </summary>
    /// <param name="migrationBuilder">The EF Core migration builder.</param>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CustomActionManifests",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                ManifestId = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                OwnerScope = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                CurrentVersion = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                SchemaVersion = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                DisplayName = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                Description = table.Column<string>(type: "TEXT", maxLength: 1024, nullable: false),
                Publisher = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                PackageId = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                DistributionType = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                ExecutionTarget = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                Status = table.Column<int>(type: "INTEGER", nullable: false),
                ConcurrencyVersion = table.Column<int>(type: "INTEGER", nullable: false),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                UpdatedAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                DeactivatedAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
                RemovedAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CustomActionManifests", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "CustomActionManifestVersions",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                RegistrationId = table.Column<Guid>(type: "TEXT", nullable: false),
                ManifestId = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                Version = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                SchemaVersion = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                Format = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                DisplayName = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                Description = table.Column<string>(type: "TEXT", maxLength: 1024, nullable: false),
                Publisher = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                License = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                HomepageUrl = table.Column<string>(type: "TEXT", maxLength: 512, nullable: true),
                PackageJson = table.Column<string>(type: "TEXT", nullable: false),
                CompatibilityJson = table.Column<string>(type: "TEXT", nullable: false),
                DependenciesJson = table.Column<string>(type: "TEXT", nullable: false),
                ActionsJson = table.Column<string>(type: "TEXT", nullable: false),
                DeprecationJson = table.Column<string>(type: "TEXT", nullable: true),
                RawManifestJson = table.Column<string>(type: "TEXT", nullable: false),
                ValidatedByRootManifestVersion = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                RegisteredAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                RegisteredBy = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CustomActionManifestVersions", x => x.Id);
                table.ForeignKey(
                    name: "FK_CustomActionManifestVersions_CustomActionManifests_RegistrationId",
                    column: x => x.RegistrationId,
                    principalTable: "CustomActionManifests",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "CustomActionManifestActions",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                RegistrationId = table.Column<Guid>(type: "TEXT", nullable: false),
                OwnerScope = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                ManifestId = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                ManifestVersion = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                ActionId = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                IntegrationFamily = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                ExecutionTarget = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                IsDeprecated = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CustomActionManifestActions", x => x.Id);
                table.ForeignKey(
                    name: "FK_CustomActionManifestActions_CustomActionManifests_RegistrationId",
                    column: x => x.RegistrationId,
                    principalTable: "CustomActionManifests",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "CustomActionManifestAuditEntries",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                RegistrationId = table.Column<Guid>(type: "TEXT", nullable: false),
                ManifestId = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                OwnerScope = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                Action = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                Version = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                Actor = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                OccurredAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                Details = table.Column<string>(type: "TEXT", maxLength: 1024, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CustomActionManifestAuditEntries", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_CustomActionManifests_OwnerScope_ManifestId",
            table: "CustomActionManifests",
            columns: ["OwnerScope", "ManifestId"],
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_CustomActionManifests_OwnerScope_Status_UpdatedAtUtc",
            table: "CustomActionManifests",
            columns: ["OwnerScope", "Status", "UpdatedAtUtc"]);

        migrationBuilder.CreateIndex(
            name: "IX_CustomActionManifestVersions_RegistrationId_Version",
            table: "CustomActionManifestVersions",
            columns: ["RegistrationId", "Version"],
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_CustomActionManifestActions_OwnerScope_ActionId",
            table: "CustomActionManifestActions",
            columns: ["OwnerScope", "ActionId"]);

        migrationBuilder.CreateIndex(
            name: "IX_CustomActionManifestActions_OwnerScope_IntegrationFamily",
            table: "CustomActionManifestActions",
            columns: ["OwnerScope", "IntegrationFamily"]);

        migrationBuilder.CreateIndex(
            name: "IX_CustomActionManifestActions_RegistrationId",
            table: "CustomActionManifestActions",
            column: "RegistrationId");

        migrationBuilder.CreateIndex(
            name: "IX_CustomActionManifestAuditEntries_OwnerScope_ManifestId_OccurredAtUtc",
            table: "CustomActionManifestAuditEntries",
            columns: ["OwnerScope", "ManifestId", "OccurredAtUtc"]);
    }

    /// <summary>
    /// Drops the custom action manifest registry tables.
    /// </summary>
    /// <param name="migrationBuilder">The EF Core migration builder.</param>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "CustomActionManifestAuditEntries");
        migrationBuilder.DropTable(name: "CustomActionManifestActions");
        migrationBuilder.DropTable(name: "CustomActionManifestVersions");
        migrationBuilder.DropTable(name: "CustomActionManifests");
    }
}
