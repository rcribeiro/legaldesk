using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class AddressMunicipality : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "MUNICIPALITY_CODE",
            table: "PERSON_ADDRESS",
            type: "NVARCHAR2(7)",
            maxLength: 7,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_PERSON_ADDRESS_MUNICIPALITY_CODE",
            table: "PERSON_ADDRESS",
            column: "MUNICIPALITY_CODE");

        migrationBuilder.AddCheckConstraint(
            name: "CK_PERSON_ADDRESS_MUNICIPALITY_CODE",
            table: "PERSON_ADDRESS",
            sql: "MUNICIPALITY_CODE IS NULL OR COUNTRY = 'BR'");

        // A Brazilian address points at an IBGE Municipality, in the Localities module (ADR-0031, ADR-0032): raw SQL, since EF
        // can't reference another module's DbContext. Localities is migrated first (ModuleRegistration order). Oracle has no
        // ON DELETE RESTRICT clause: its default (NO ACTION) refuses deleting a referenced row, the same behaviour.
        migrationBuilder.Sql("ALTER TABLE PERSON_ADDRESS ADD CONSTRAINT FK_PERSON_ADDRESS_MUNICIPALITY FOREIGN KEY (MUNICIPALITY_CODE) REFERENCES MUNICIPALITY (IBGE_CODE)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("ALTER TABLE PERSON_ADDRESS DROP CONSTRAINT FK_PERSON_ADDRESS_MUNICIPALITY");

        migrationBuilder.DropIndex(
            name: "IX_PERSON_ADDRESS_MUNICIPALITY_CODE",
            table: "PERSON_ADDRESS");

        migrationBuilder.DropCheckConstraint(
            name: "CK_PERSON_ADDRESS_MUNICIPALITY_CODE",
            table: "PERSON_ADDRESS");

        migrationBuilder.DropColumn(
            name: "MUNICIPALITY_CODE",
            table: "PERSON_ADDRESS");
    }
}
