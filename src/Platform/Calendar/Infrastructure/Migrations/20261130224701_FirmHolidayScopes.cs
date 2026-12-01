using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Calendar.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class FirmHolidayScopes : Microsoft.EntityFrameworkCore.Migrations.Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_firm_holiday_holiday_date_every_year",
                table: "firm_holiday");

            migrationBuilder.AlterColumn<string>(
                name: "name",
                table: "firm_holiday",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(100)",
                oldMaxLength: 100);

            migrationBuilder.AddColumn<string>(
                name: "code",
                table: "firm_holiday",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "country_code",
                table: "firm_holiday",
                type: "character varying(2)",
                maxLength: 2,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "counts_for_deadlines",
                table: "firm_holiday",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "hours_off",
                table: "firm_holiday",
                type: "numeric(4,2)",
                precision: 4,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "municipality_code",
                table: "firm_holiday",
                type: "character varying(7)",
                maxLength: 7,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "office_id",
                table: "firm_holiday",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "scope",
                table: "firm_holiday",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Firm");

            migrationBuilder.AddColumn<string>(
                name: "scope_key",
                table: "firm_holiday",
                type: "character varying(60)",
                maxLength: 60,
                nullable: false,
                defaultValue: "firm");

            migrationBuilder.AddColumn<string>(
                name: "source",
                table: "firm_holiday",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Manual");

            migrationBuilder.AddColumn<string>(
                name: "uf",
                table: "firm_holiday",
                type: "character varying(2)",
                maxLength: 2,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_firm_holiday_code",
                table: "firm_holiday",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_firm_holiday_holiday_date",
                table: "firm_holiday",
                column: "holiday_date");

            migrationBuilder.CreateIndex(
                name: "ix_firm_holiday_municipality_code",
                table: "firm_holiday",
                column: "municipality_code");

            migrationBuilder.CreateIndex(
                name: "ix_firm_holiday_office_id",
                table: "firm_holiday",
                column: "office_id");

            migrationBuilder.CreateIndex(
                name: "ix_firm_holiday_scope_key_holiday_date_every_year",
                table: "firm_holiday",
                columns: new[] { "scope_key", "holiday_date", "every_year" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_FIRM_HOLIDAY_HOURS_OFF",
                table: "firm_holiday",
                sql: "hours_off BETWEEN 0.01 AND 23.99");

            migrationBuilder.AddCheckConstraint(
                name: "CK_FIRM_HOLIDAY_SCOPE",
                table: "firm_holiday",
                sql: "scope IN ('Firm', 'National', 'State', 'Municipality', 'Office')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_FIRM_HOLIDAY_SCOPE_KEY",
                table: "firm_holiday",
                sql: "(scope = 'Firm' AND country_code IS NULL AND uf IS NULL AND municipality_code IS NULL AND office_id IS NULL) OR (scope = 'National' AND country_code IS NOT NULL AND uf IS NULL AND municipality_code IS NULL AND office_id IS NULL) OR (scope = 'State' AND country_code IS NULL AND uf IS NOT NULL AND municipality_code IS NULL AND office_id IS NULL) OR (scope = 'Municipality' AND country_code IS NULL AND uf IS NULL AND municipality_code IS NOT NULL AND office_id IS NULL) OR (scope = 'Office' AND country_code IS NULL AND uf IS NULL AND municipality_code IS NULL AND office_id IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_FIRM_HOLIDAY_SOURCE",
                table: "firm_holiday",
                sql: "source IN ('Manual', 'Law', 'Curated', 'Import', 'Preload')");

            // Migrated rows came from the Pre-load; every existing row is a whole-firm holiday, today's behaviour (ADR-0054 §1).
            migrationBuilder.Sql("UPDATE firm_holiday SET source = 'Preload' WHERE legacy_source IS NOT NULL");

            // A municipal holiday points at an IBGE Municipality (Localities) and a one-Office holiday at Legal's Office
            // (ADR-0031, ADR-0054 §12): raw SQL, since EF can't reference another module's DbContext; both are migrated before Calendar.
            migrationBuilder.Sql("ALTER TABLE firm_holiday ADD CONSTRAINT fk_firm_holiday_municipality FOREIGN KEY (municipality_code) REFERENCES municipality (ibge_code) ON DELETE RESTRICT");
            migrationBuilder.Sql("ALTER TABLE firm_holiday ADD CONSTRAINT fk_firm_holiday_office FOREIGN KEY (office_id) REFERENCES office (id) ON DELETE RESTRICT");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE firm_holiday DROP CONSTRAINT fk_firm_holiday_office");
            migrationBuilder.Sql("ALTER TABLE firm_holiday DROP CONSTRAINT fk_firm_holiday_municipality");

            migrationBuilder.DropIndex(
                name: "ix_firm_holiday_code",
                table: "firm_holiday");

            migrationBuilder.DropIndex(
                name: "ix_firm_holiday_holiday_date",
                table: "firm_holiday");

            migrationBuilder.DropIndex(
                name: "ix_firm_holiday_municipality_code",
                table: "firm_holiday");

            migrationBuilder.DropIndex(
                name: "ix_firm_holiday_office_id",
                table: "firm_holiday");

            migrationBuilder.DropIndex(
                name: "ix_firm_holiday_scope_key_holiday_date_every_year",
                table: "firm_holiday");

            migrationBuilder.DropCheckConstraint(
                name: "CK_FIRM_HOLIDAY_HOURS_OFF",
                table: "firm_holiday");

            migrationBuilder.DropCheckConstraint(
                name: "CK_FIRM_HOLIDAY_SCOPE",
                table: "firm_holiday");

            migrationBuilder.DropCheckConstraint(
                name: "CK_FIRM_HOLIDAY_SCOPE_KEY",
                table: "firm_holiday");

            migrationBuilder.DropCheckConstraint(
                name: "CK_FIRM_HOLIDAY_SOURCE",
                table: "firm_holiday");

            migrationBuilder.DropColumn(
                name: "code",
                table: "firm_holiday");

            migrationBuilder.DropColumn(
                name: "country_code",
                table: "firm_holiday");

            migrationBuilder.DropColumn(
                name: "counts_for_deadlines",
                table: "firm_holiday");

            migrationBuilder.DropColumn(
                name: "hours_off",
                table: "firm_holiday");

            migrationBuilder.DropColumn(
                name: "municipality_code",
                table: "firm_holiday");

            migrationBuilder.DropColumn(
                name: "office_id",
                table: "firm_holiday");

            migrationBuilder.DropColumn(
                name: "scope",
                table: "firm_holiday");

            migrationBuilder.DropColumn(
                name: "scope_key",
                table: "firm_holiday");

            migrationBuilder.DropColumn(
                name: "source",
                table: "firm_holiday");

            migrationBuilder.DropColumn(
                name: "uf",
                table: "firm_holiday");

            migrationBuilder.AlterColumn<string>(
                name: "name",
                table: "firm_holiday",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(200)",
                oldMaxLength: 200);

            migrationBuilder.CreateIndex(
                name: "ix_firm_holiday_holiday_date_every_year",
                table: "firm_holiday",
                columns: new[] { "holiday_date", "every_year" },
                unique: true);
        }
    }
}
