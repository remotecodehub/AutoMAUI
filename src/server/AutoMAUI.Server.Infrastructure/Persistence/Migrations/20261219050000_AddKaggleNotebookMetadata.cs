using Microsoft.EntityFrameworkCore.Migrations;

namespace AutoMAUI.Server.Infrastructure.Persistence.Migrations;

/// <summary>
/// Additive migration adding non-secret notebook execution metadata columns to <c>ProvisionedInferenceInstances</c>
/// for Stage 09.02 Kaggle Notebooks support.
/// </summary>
public partial class AddKaggleNotebookMetadata : Migration
{
    /// <summary>
    /// Adds nullable notebook metadata columns without affecting existing rows.
    /// </summary>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(name: "NotebookUrl", table: "ProvisionedInferenceInstances", type: "TEXT", maxLength: 512, nullable: true);
        migrationBuilder.AddColumn<string>(name: "ExecutionMode", table: "ProvisionedInferenceInstances", type: "TEXT", maxLength: 32, nullable: true);
        migrationBuilder.AddColumn<string>(name: "DetectedAccelerator", table: "ProvisionedInferenceInstances", type: "TEXT", maxLength: 128, nullable: true);
        migrationBuilder.AddColumn<string>(name: "OutputArtifactsSummary", table: "ProvisionedInferenceInstances", type: "TEXT", maxLength: 1024, nullable: true);
        migrationBuilder.AddColumn<DateTimeOffset>(name: "CompletedAtUtc", table: "ProvisionedInferenceInstances", type: "TEXT", nullable: true);
    }

    /// <summary>
    /// Removes the added notebook metadata columns.
    /// </summary>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "NotebookUrl", table: "ProvisionedInferenceInstances");
        migrationBuilder.DropColumn(name: "ExecutionMode", table: "ProvisionedInferenceInstances");
        migrationBuilder.DropColumn(name: "DetectedAccelerator", table: "ProvisionedInferenceInstances");
        migrationBuilder.DropColumn(name: "OutputArtifactsSummary", table: "ProvisionedInferenceInstances");
        migrationBuilder.DropColumn(name: "CompletedAtUtc", table: "ProvisionedInferenceInstances");
    }
}
