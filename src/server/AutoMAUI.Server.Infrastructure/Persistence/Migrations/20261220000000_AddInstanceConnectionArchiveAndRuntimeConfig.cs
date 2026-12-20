using Microsoft.EntityFrameworkCore.Migrations;

namespace AutoMAUI.Server.Infrastructure.Persistence.Migrations;

/// <summary>
/// Additive migration adding instance connection/archive columns (<c>IsConnected</c>, <c>IsArchived</c>, <c>ArchivedAtUtc</c>)
/// to <c>ProvisionedInferenceInstances</c> and the <c>RuntimeConfigurationOverrides</c> table for Root-managed non-secret overrides.
/// Preserves all existing tables, rows, and encryption keys untouched.
/// </summary>
public partial class AddInstanceConnectionArchiveAndRuntimeConfig : Migration
{
    /// <summary>
    /// Adds the new instance lifecycle columns and runtime configuration overrides table.
    /// </summary>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "IsConnected",
            table: "ProvisionedInferenceInstances",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "IsArchived",
            table: "ProvisionedInferenceInstances",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "ArchivedAtUtc",
            table: "ProvisionedInferenceInstances",
            type: "TEXT",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "RuntimeConfigurationOverrides",
            columns: table => new
            {
                Key = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                Category = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                Value = table.Column<string>(type: "TEXT", maxLength: 2048, nullable: true),
                UpdatedByUserId = table.Column<string>(type: "TEXT", maxLength: 450, nullable: false),
                UpdatedAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RuntimeConfigurationOverrides", x => x.Key);
            });

        migrationBuilder.CreateIndex(
            name: "IX_RuntimeConfigurationOverrides_Category",
            table: "RuntimeConfigurationOverrides",
            column: "Category");
    }

    /// <summary>
    /// Drops the <c>RuntimeConfigurationOverrides</c> table and instance lifecycle columns.
    /// </summary>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "RuntimeConfigurationOverrides");

        migrationBuilder.DropColumn(
            name: "IsConnected",
            table: "ProvisionedInferenceInstances");

        migrationBuilder.DropColumn(
            name: "IsArchived",
            table: "ProvisionedInferenceInstances");

        migrationBuilder.DropColumn(
            name: "ArchivedAtUtc",
            table: "ProvisionedInferenceInstances");
    }
}
