using Microsoft.EntityFrameworkCore.Migrations;

namespace AutoMAUI.Server.Infrastructure.Persistence.Migrations;

/// <summary>
/// Additive migration adding the centralized <c>EncryptedSecrets</c> table for at-rest authenticated secret storage.
/// Preserves all existing tables and rows untouched.
/// </summary>
public partial class AddEncryptedSecretStore : Migration
{
    /// <summary>
    /// Creates the <c>EncryptedSecrets</c> table and indexes.
    /// </summary>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "EncryptedSecrets",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Reference = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                Provider = table.Column<int>(type: "INTEGER", nullable: true),
                Category = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                Description = table.Column<string>(type: "TEXT", maxLength: 512, nullable: true),
                EncryptedValue = table.Column<string>(type: "TEXT", nullable: false),
                KeyVersion = table.Column<int>(type: "INTEGER", nullable: false),
                CreatedByUserId = table.Column<string>(type: "TEXT", maxLength: 450, nullable: false),
                UpdatedByUserId = table.Column<string>(type: "TEXT", maxLength: 450, nullable: false),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                UpdatedAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                LastRotatedAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_EncryptedSecrets", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_EncryptedSecrets_Reference",
            table: "EncryptedSecrets",
            column: "Reference",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_EncryptedSecrets_Provider",
            table: "EncryptedSecrets",
            column: "Provider");
    }

    /// <summary>
    /// Drops the <c>EncryptedSecrets</c> table.
    /// </summary>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "EncryptedSecrets");
    }
}
