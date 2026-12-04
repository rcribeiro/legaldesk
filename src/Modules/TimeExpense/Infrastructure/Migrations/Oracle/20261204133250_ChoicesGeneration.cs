using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class ChoicesGeneration : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CHOICES_GENERATION",
            columns: table => new
            {
                ID = table.Column<int>(type: "NUMBER(10)", nullable: false),
                GENERATION = table.Column<long>(type: "NUMBER(19)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CHOICES_GENERATION", x => x.ID);
            });

        // The Tenant's one review choices version stamp (ChoicesGeneration), incremented by every Activity Type or Professional change.
        migrationBuilder.InsertData(table: "CHOICES_GENERATION", columns: ["ID", "GENERATION"], values: [1, 0L]);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "CHOICES_GENERATION");
    }
}
