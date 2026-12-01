using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class AccessGeneration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ACCESS_GENERATION",
                columns: table => new
                {
                    ID = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    GENERATION = table.Column<long>(type: "NUMBER(19)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ACCESS_GENERATION", x => x.ID);
                });

            // The Tenant's one access version stamp (AccessGeneration), incremented by every access change.
            migrationBuilder.InsertData(table: "ACCESS_GENERATION", columns: ["ID", "GENERATION"], values: new object[] { 1, 0L });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ACCESS_GENERATION");
        }
    }
}
