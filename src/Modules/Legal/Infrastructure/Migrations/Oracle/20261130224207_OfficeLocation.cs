using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class OfficeLocation : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "COUNTRY_CODE",
            table: "OFFICE",
            type: "NVARCHAR2(2)",
            maxLength: 2,
            nullable: false,
            defaultValue: "BR");

        migrationBuilder.AddColumn<string>(
            name: "MUNICIPALITY_CODE",
            table: "OFFICE",
            type: "NVARCHAR2(7)",
            maxLength: 7,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_OFFICE_MUNICIPALITY_CODE",
            table: "OFFICE",
            column: "MUNICIPALITY_CODE");

        migrationBuilder.AddCheckConstraint(
            name: "CK_OFFICE_MUNICIPALITY_CODE",
            table: "OFFICE",
            sql: "MUNICIPALITY_CODE IS NULL OR COUNTRY_CODE = 'BR'");

        // An Office in Brazil points at an IBGE Municipality (ADR-0031, ADR-0032, ADR-0054 §2): raw SQL. Oracle has no ON DELETE
        // RESTRICT clause: its default (NO ACTION) refuses deleting a referenced row, the same behaviour.
        migrationBuilder.Sql("ALTER TABLE OFFICE ADD CONSTRAINT FK_OFFICE_MUNICIPALITY FOREIGN KEY (MUNICIPALITY_CODE) REFERENCES MUNICIPALITY (IBGE_CODE)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("ALTER TABLE OFFICE DROP CONSTRAINT FK_OFFICE_MUNICIPALITY");

        migrationBuilder.DropIndex(
            name: "IX_OFFICE_MUNICIPALITY_CODE",
            table: "OFFICE");

        migrationBuilder.DropCheckConstraint(
            name: "CK_OFFICE_MUNICIPALITY_CODE",
            table: "OFFICE");

        migrationBuilder.DropColumn(
            name: "COUNTRY_CODE",
            table: "OFFICE");

        migrationBuilder.DropColumn(
            name: "MUNICIPALITY_CODE",
            table: "OFFICE");
    }
}
