using Microsoft.EntityFrameworkCore.Migrations;

namespace AutoMAUI.Server.Infrastructure.Persistence.Migrations;

/// <summary>
/// Additive migration introducing <c>ProvisionedInferenceInstances</c> for Stage 09.01 compute provisioning tracking.
/// </summary>
public partial class AddInferenceProvisioning : Migration
{
    /// <summary>
    /// Creates the <c>ProvisionedInferenceInstances</c> table and indexes.
    /// </summary>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ProvisionedInferenceInstances",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Provider = table.Column<int>(type: "INTEGER", nullable: false),
                ProviderResourceId = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                RuntimeRole = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                ModelRepoId = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                ModelFilename = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                ModelRevision = table.Column<string>(type: "TEXT", maxLength: 128, nullable: true),
                RequestedGpuType = table.Column<string>(type: "TEXT", maxLength: 128, nullable: true),
                RequestedGpuCount = table.Column<int>(type: "INTEGER", nullable: false),
                RequestedVramGb = table.Column<int>(type: "INTEGER", nullable: true),
                ContextSize = table.Column<int>(type: "INTEGER", nullable: false),
                GpuLayers = table.Column<int>(type: "INTEGER", nullable: false),
                State = table.Column<int>(type: "INTEGER", nullable: false),
                InferenceEndpoint = table.Column<string>(type: "TEXT", maxLength: 512, nullable: true),
                TunnelMode = table.Column<int>(type: "INTEGER", nullable: false),
                TunnelEndpoint = table.Column<string>(type: "TEXT", maxLength: 512, nullable: true),
                NotebookSessionName = table.Column<string>(type: "TEXT", maxLength: 128, nullable: true),
                NotebookExecutionStatus = table.Column<string>(type: "TEXT", maxLength: 128, nullable: true),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                UpdatedAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                LastHealthCheckAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
                LastErrorCode = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                LastErrorMessage = table.Column<string>(type: "TEXT", maxLength: 1024, nullable: true),
                TerminatedAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
                IsStaleEndpoint = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ProvisionedInferenceInstances", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ProvisionedInferenceInstances_Provider_State",
            table: "ProvisionedInferenceInstances",
            columns: ["Provider", "State"]);
    }

    /// <summary>
    /// Drops the <c>ProvisionedInferenceInstances</c> table.
    /// </summary>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "ProvisionedInferenceInstances");
    }
}
