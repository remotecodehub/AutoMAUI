using Microsoft.EntityFrameworkCore.Migrations;

namespace AutoMAUI.Server.Infrastructure.Persistence.Migrations;

/// <summary>
/// Initial non-destructive relational schema for workflow definitions, immutable revisions, and execution records.
/// </summary>
public partial class InitialWorkflowSchema : Migration
{
    /// <summary>
    /// Creates the workflow persistence tables, foreign keys, and uniqueness indexes.
    /// </summary>
    /// <param name="migrationBuilder">The EF Core migration builder.</param>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "WorkflowDefinitions",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                NormalizedName = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                Description = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false),
                Status = table.Column<int>(type: "INTEGER", nullable: false),
                CurrentRevisionNumber = table.Column<int>(type: "INTEGER", nullable: false),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                UpdatedAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WorkflowDefinitions", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "WorkflowRevisions",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                WorkflowDefinitionId = table.Column<Guid>(type: "TEXT", nullable: false),
                RevisionNumber = table.Column<int>(type: "INTEGER", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                Description = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false),
                StepsJson = table.Column<string>(type: "TEXT", nullable: false),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WorkflowRevisions", x => x.Id);
                table.ForeignKey(
                    name: "FK_WorkflowRevisions_WorkflowDefinitions_WorkflowDefinitionId",
                    column: x => x.WorkflowDefinitionId,
                    principalTable: "WorkflowDefinitions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "WorkflowExecutions",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                WorkflowDefinitionId = table.Column<Guid>(type: "TEXT", nullable: false),
                WorkflowRevisionId = table.Column<Guid>(type: "TEXT", nullable: false),
                RevisionNumber = table.Column<int>(type: "INTEGER", nullable: false),
                Status = table.Column<int>(type: "INTEGER", nullable: false),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                StartedAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
                CompletedAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
                FailureMessage = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WorkflowExecutions", x => x.Id);
                table.ForeignKey(
                    name: "FK_WorkflowExecutions_WorkflowDefinitions_WorkflowDefinitionId",
                    column: x => x.WorkflowDefinitionId,
                    principalTable: "WorkflowDefinitions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_WorkflowExecutions_WorkflowRevisions_WorkflowRevisionId",
                    column: x => x.WorkflowRevisionId,
                    principalTable: "WorkflowRevisions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_WorkflowDefinitions_NormalizedName",
            table: "WorkflowDefinitions",
            column: "NormalizedName",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_WorkflowExecutions_WorkflowDefinitionId_CreatedAtUtc",
            table: "WorkflowExecutions",
            columns: ["WorkflowDefinitionId", "CreatedAtUtc"]);

        migrationBuilder.CreateIndex(
            name: "IX_WorkflowExecutions_WorkflowRevisionId",
            table: "WorkflowExecutions",
            column: "WorkflowRevisionId");

        migrationBuilder.CreateIndex(
            name: "IX_WorkflowRevisions_WorkflowDefinitionId_RevisionNumber",
            table: "WorkflowRevisions",
            columns: ["WorkflowDefinitionId", "RevisionNumber"],
            unique: true);
    }

    /// <summary>
    /// Drops the workflow persistence tables created by <see cref="Up"/>.
    /// </summary>
    /// <param name="migrationBuilder">The EF Core migration builder.</param>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "WorkflowExecutions");
        migrationBuilder.DropTable(name: "WorkflowRevisions");
        migrationBuilder.DropTable(name: "WorkflowDefinitions");
    }
}
