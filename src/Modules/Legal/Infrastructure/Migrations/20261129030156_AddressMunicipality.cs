using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddressMunicipality : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "municipality_code",
                table: "person_address",
                type: "character varying(7)",
                maxLength: 7,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_person_address_municipality_code",
                table: "person_address",
                column: "municipality_code");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PERSON_ADDRESS_MUNICIPALITY_CODE",
                table: "person_address",
                sql: "municipality_code IS NULL OR country = 'BR'");

            // A Brazilian address points at an IBGE Municipality, in the Localities module (ADR-0031, ADR-0032): raw SQL, since EF
            // can't reference another module's DbContext. Localities is migrated first (ModuleRegistration order).
            migrationBuilder.Sql("ALTER TABLE person_address ADD CONSTRAINT fk_person_address_municipality FOREIGN KEY (municipality_code) REFERENCES municipality (ibge_code) ON DELETE RESTRICT");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE person_address DROP CONSTRAINT fk_person_address_municipality");

            migrationBuilder.DropIndex(
                name: "ix_person_address_municipality_code",
                table: "person_address");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PERSON_ADDRESS_MUNICIPALITY_CODE",
                table: "person_address");

            migrationBuilder.DropColumn(
                name: "municipality_code",
                table: "person_address");
        }
    }
}
