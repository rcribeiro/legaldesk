using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ChoicesGeneration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "choices_generation",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    generation = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_choices_generation", x => x.id);
                });

            // The Tenant's one review choices version stamp (ChoicesGeneration), incremented by every Activity Type or Professional change.
            migrationBuilder.InsertData(table: "choices_generation", columns: ["id", "generation"], values: [1, 0L]);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "choices_generation");
        }
    }
}
