using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class OfficeLocation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "country_code",
                table: "office",
                type: "character varying(2)",
                maxLength: 2,
                nullable: false,
                defaultValue: "BR");

            migrationBuilder.AddColumn<string>(
                name: "municipality_code",
                table: "office",
                type: "character varying(7)",
                maxLength: 7,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_office_municipality_code",
                table: "office",
                column: "municipality_code");

            migrationBuilder.AddCheckConstraint(
                name: "CK_OFFICE_MUNICIPALITY_CODE",
                table: "office",
                sql: "municipality_code IS NULL OR country_code = 'BR'");

            // An Office in Brazil points at an IBGE Municipality, in the Localities module (ADR-0031, ADR-0032, ADR-0054 §2):
            // raw SQL, since EF can't reference another module's DbContext. Localities is migrated first (ModuleRegistration order).
            migrationBuilder.Sql("ALTER TABLE office ADD CONSTRAINT fk_office_municipality FOREIGN KEY (municipality_code) REFERENCES municipality (ibge_code) ON DELETE RESTRICT");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE office DROP CONSTRAINT fk_office_municipality");

            migrationBuilder.DropIndex(
                name: "ix_office_municipality_code",
                table: "office");

            migrationBuilder.DropCheckConstraint(
                name: "CK_OFFICE_MUNICIPALITY_CODE",
                table: "office");

            migrationBuilder.DropColumn(
                name: "country_code",
                table: "office");

            migrationBuilder.DropColumn(
                name: "municipality_code",
                table: "office");
        }
    }
}
