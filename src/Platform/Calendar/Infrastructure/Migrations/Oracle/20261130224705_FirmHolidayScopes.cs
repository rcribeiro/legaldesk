using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Calendar.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class FirmHolidayScopes : Microsoft.EntityFrameworkCore.Migrations.Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_FIRM_HOLIDAY_HOLIDAY_DATE_EVERY_YEAR",
            table: "FIRM_HOLIDAY");

        migrationBuilder.AlterColumn<string>(
            name: "NAME",
            table: "FIRM_HOLIDAY",
            type: "NVARCHAR2(200)",
            maxLength: 200,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "NVARCHAR2(100)",
            oldMaxLength: 100);

        migrationBuilder.AddColumn<string>(
            name: "CODE",
            table: "FIRM_HOLIDAY",
            type: "NVARCHAR2(50)",
            maxLength: 50,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "COUNTRY_CODE",
            table: "FIRM_HOLIDAY",
            type: "NVARCHAR2(2)",
            maxLength: 2,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "COUNTS_FOR_DEADLINES",
            table: "FIRM_HOLIDAY",
            type: "NUMBER(1)",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<decimal>(
            name: "HOURS_OFF",
            table: "FIRM_HOLIDAY",
            type: "DECIMAL(4,2)",
            precision: 4,
            scale: 2,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "MUNICIPALITY_CODE",
            table: "FIRM_HOLIDAY",
            type: "NVARCHAR2(7)",
            maxLength: 7,
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "OFFICE_ID",
            table: "FIRM_HOLIDAY",
            type: "RAW(16)",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "SCOPE",
            table: "FIRM_HOLIDAY",
            type: "NVARCHAR2(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: "Firm");

        migrationBuilder.AddColumn<string>(
            name: "SCOPE_KEY",
            table: "FIRM_HOLIDAY",
            type: "NVARCHAR2(60)",
            maxLength: 60,
            nullable: false,
            defaultValue: "firm");

        migrationBuilder.AddColumn<string>(
            name: "SOURCE",
            table: "FIRM_HOLIDAY",
            type: "NVARCHAR2(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: "Manual");

        migrationBuilder.AddColumn<string>(
            name: "UF",
            table: "FIRM_HOLIDAY",
            type: "NVARCHAR2(2)",
            maxLength: 2,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_FIRM_HOLIDAY_CODE",
            table: "FIRM_HOLIDAY",
            column: "CODE",
            unique: true,
            filter: "\"CODE\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_FIRM_HOLIDAY_HOLIDAY_DATE",
            table: "FIRM_HOLIDAY",
            column: "HOLIDAY_DATE");

        migrationBuilder.CreateIndex(
            name: "IX_FIRM_HOLIDAY_MUNICIPALITY_CODE",
            table: "FIRM_HOLIDAY",
            column: "MUNICIPALITY_CODE");

        migrationBuilder.CreateIndex(
            name: "IX_FIRM_HOLIDAY_OFFICE_ID",
            table: "FIRM_HOLIDAY",
            column: "OFFICE_ID");

        migrationBuilder.CreateIndex(
            name: "IX_FIRM_HOLIDAY_SCOPE_KEY_HOLIDAY_DATE_EVERY_YEAR",
            table: "FIRM_HOLIDAY",
            columns: new[] { "SCOPE_KEY", "HOLIDAY_DATE", "EVERY_YEAR" },
            unique: true);

        migrationBuilder.AddCheckConstraint(
            name: "CK_FIRM_HOLIDAY_HOURS_OFF",
            table: "FIRM_HOLIDAY",
            sql: "HOURS_OFF BETWEEN 0.01 AND 23.99");

        migrationBuilder.AddCheckConstraint(
            name: "CK_FIRM_HOLIDAY_SCOPE",
            table: "FIRM_HOLIDAY",
            sql: "SCOPE IN ('Firm', 'National', 'State', 'Municipality', 'Office')");

        migrationBuilder.AddCheckConstraint(
            name: "CK_FIRM_HOLIDAY_SCOPE_KEY",
            table: "FIRM_HOLIDAY",
            sql: "(SCOPE = 'Firm' AND COUNTRY_CODE IS NULL AND UF IS NULL AND MUNICIPALITY_CODE IS NULL AND OFFICE_ID IS NULL) OR (SCOPE = 'National' AND COUNTRY_CODE IS NOT NULL AND UF IS NULL AND MUNICIPALITY_CODE IS NULL AND OFFICE_ID IS NULL) OR (SCOPE = 'State' AND COUNTRY_CODE IS NULL AND UF IS NOT NULL AND MUNICIPALITY_CODE IS NULL AND OFFICE_ID IS NULL) OR (SCOPE = 'Municipality' AND COUNTRY_CODE IS NULL AND UF IS NULL AND MUNICIPALITY_CODE IS NOT NULL AND OFFICE_ID IS NULL) OR (SCOPE = 'Office' AND COUNTRY_CODE IS NULL AND UF IS NULL AND MUNICIPALITY_CODE IS NULL AND OFFICE_ID IS NOT NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "CK_FIRM_HOLIDAY_SOURCE",
            table: "FIRM_HOLIDAY",
            sql: "SOURCE IN ('Manual', 'Law', 'Curated', 'Import', 'Preload')");

        // Migrated rows came from the Pre-load; every existing row is a whole-firm holiday, today's behaviour (ADR-0054 §1).
        migrationBuilder.Sql("UPDATE FIRM_HOLIDAY SET SOURCE = 'Preload' WHERE LEGACY_SOURCE IS NOT NULL");

        // A municipal holiday points at an IBGE Municipality (Localities) and a one-Office holiday at Legal's Office
        // (ADR-0031, ADR-0054 §12): raw SQL, both modules are migrated before Calendar. Oracle's default (NO ACTION) refuses
        // deleting a referenced row, as ON DELETE RESTRICT does.
        migrationBuilder.Sql("ALTER TABLE FIRM_HOLIDAY ADD CONSTRAINT FK_FIRM_HOLIDAY_MUNICIPALITY FOREIGN KEY (MUNICIPALITY_CODE) REFERENCES MUNICIPALITY (IBGE_CODE)");
        migrationBuilder.Sql("ALTER TABLE FIRM_HOLIDAY ADD CONSTRAINT FK_FIRM_HOLIDAY_OFFICE FOREIGN KEY (OFFICE_ID) REFERENCES OFFICE (ID)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("ALTER TABLE FIRM_HOLIDAY DROP CONSTRAINT FK_FIRM_HOLIDAY_OFFICE");
        migrationBuilder.Sql("ALTER TABLE FIRM_HOLIDAY DROP CONSTRAINT FK_FIRM_HOLIDAY_MUNICIPALITY");

        migrationBuilder.DropIndex(
            name: "IX_FIRM_HOLIDAY_CODE",
            table: "FIRM_HOLIDAY");

        migrationBuilder.DropIndex(
            name: "IX_FIRM_HOLIDAY_HOLIDAY_DATE",
            table: "FIRM_HOLIDAY");

        migrationBuilder.DropIndex(
            name: "IX_FIRM_HOLIDAY_MUNICIPALITY_CODE",
            table: "FIRM_HOLIDAY");

        migrationBuilder.DropIndex(
            name: "IX_FIRM_HOLIDAY_OFFICE_ID",
            table: "FIRM_HOLIDAY");

        migrationBuilder.DropIndex(
            name: "IX_FIRM_HOLIDAY_SCOPE_KEY_HOLIDAY_DATE_EVERY_YEAR",
            table: "FIRM_HOLIDAY");

        migrationBuilder.DropCheckConstraint(
            name: "CK_FIRM_HOLIDAY_HOURS_OFF",
            table: "FIRM_HOLIDAY");

        migrationBuilder.DropCheckConstraint(
            name: "CK_FIRM_HOLIDAY_SCOPE",
            table: "FIRM_HOLIDAY");

        migrationBuilder.DropCheckConstraint(
            name: "CK_FIRM_HOLIDAY_SCOPE_KEY",
            table: "FIRM_HOLIDAY");

        migrationBuilder.DropCheckConstraint(
            name: "CK_FIRM_HOLIDAY_SOURCE",
            table: "FIRM_HOLIDAY");

        migrationBuilder.DropColumn(
            name: "CODE",
            table: "FIRM_HOLIDAY");

        migrationBuilder.DropColumn(
            name: "COUNTRY_CODE",
            table: "FIRM_HOLIDAY");

        migrationBuilder.DropColumn(
            name: "COUNTS_FOR_DEADLINES",
            table: "FIRM_HOLIDAY");

        migrationBuilder.DropColumn(
            name: "HOURS_OFF",
            table: "FIRM_HOLIDAY");

        migrationBuilder.DropColumn(
            name: "MUNICIPALITY_CODE",
            table: "FIRM_HOLIDAY");

        migrationBuilder.DropColumn(
            name: "OFFICE_ID",
            table: "FIRM_HOLIDAY");

        migrationBuilder.DropColumn(
            name: "SCOPE",
            table: "FIRM_HOLIDAY");

        migrationBuilder.DropColumn(
            name: "SCOPE_KEY",
            table: "FIRM_HOLIDAY");

        migrationBuilder.DropColumn(
            name: "SOURCE",
            table: "FIRM_HOLIDAY");

        migrationBuilder.DropColumn(
            name: "UF",
            table: "FIRM_HOLIDAY");

        migrationBuilder.AlterColumn<string>(
            name: "NAME",
            table: "FIRM_HOLIDAY",
            type: "NVARCHAR2(100)",
            maxLength: 100,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "NVARCHAR2(200)",
            oldMaxLength: 200);

        migrationBuilder.CreateIndex(
            name: "IX_FIRM_HOLIDAY_HOLIDAY_DATE_EVERY_YEAR",
            table: "FIRM_HOLIDAY",
            columns: new[] { "HOLIDAY_DATE", "EVERY_YEAR" },
            unique: true);
    }
}
