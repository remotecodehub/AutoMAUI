using Microsoft.EntityFrameworkCore.Migrations;

namespace AutoMAUI.Server.Infrastructure.Persistence.Migrations;

/// <summary>
/// Additive migration introducing runtime instance correlation storage on workflow execution records.
/// </summary>
public partial class AddExecutionRuntimeCorrelation : Migration
{
    /// <summary>
    /// Adds the nullable <c>RuntimeInstanceId</c> column and supporting index to <c>WorkflowExecutions</c>.
    /// </summary>
    /// <param name="migrationBuilder">The EF Core migration builder.</param>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "RuntimeInstanceId",
            table: "WorkflowExecutions",
            type: "TEXT",
            maxLength: 128,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_WorkflowExecutions_RuntimeInstanceId",
            table: "WorkflowExecutions",
            column: "RuntimeInstanceId");
    }

    /// <summary>
    /// Removes the <c>RuntimeInstanceId</c> index and column from <c>WorkflowExecutions</c>.
    /// </summary>
    /// <param name="migrationBuilder">The EF Core migration builder.</param>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_WorkflowExecutions_RuntimeInstanceId",
            table: "WorkflowExecutions");

        migrationBuilder.DropColumn(
            name: "RuntimeInstanceId",
            table: "WorkflowExecutions");
    }
}
