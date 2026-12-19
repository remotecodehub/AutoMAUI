using Microsoft.EntityFrameworkCore.Migrations;

namespace AutoMAUI.Server.Infrastructure.Persistence.Migrations;

/// <summary>
/// Additive migration adding nullable safe execution outputs storage to <c>WorkflowExecutions</c>.
/// </summary>
public partial class AddExecutionOutputs : Migration
{
    /// <summary>
    /// Adds the nullable <c>OutputsJson</c> column to <c>WorkflowExecutions</c>.
    /// </summary>
    /// <param name="migrationBuilder">The EF Core migration builder.</param>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "OutputsJson",
            table: "WorkflowExecutions",
            type: "TEXT",
            nullable: true);
    }

    /// <summary>
    /// Removes the <c>OutputsJson</c> column from <c>WorkflowExecutions</c>.
    /// </summary>
    /// <param name="migrationBuilder">The EF Core migration builder.</param>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "OutputsJson",
            table: "WorkflowExecutions");
    }
}
