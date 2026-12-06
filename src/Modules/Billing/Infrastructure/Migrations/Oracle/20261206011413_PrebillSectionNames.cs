using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class PrebillSectionNames : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "CLIENT_CODE",
            table: "PREBILL_MATTER",
            type: "NVARCHAR2(120)",
            maxLength: 120,
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "CLIENT_ID",
            table: "PREBILL_MATTER",
            type: "RAW(16)",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "CLIENT_NAME",
            table: "PREBILL_MATTER",
            type: "NVARCHAR2(255)",
            maxLength: 255,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "MATTER_CODE",
            table: "PREBILL_MATTER",
            type: "NVARCHAR2(120)",
            maxLength: 120,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "MATTER_TITLE",
            table: "PREBILL_MATTER",
            type: "NVARCHAR2(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "RESPONSIBLE_PARTNER_ID",
            table: "PREBILL_MATTER",
            type: "RAW(16)",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "RESPONSIBLE_PARTNER_NAME",
            table: "PREBILL_MATTER",
            type: "NVARCHAR2(255)",
            maxLength: 255,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "REVIEWER_NAME",
            table: "PREBILL_MATTER",
            type: "NVARCHAR2(255)",
            maxLength: 255,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "SECTION_NAMES",
            table: "PREBILL",
            type: "NUMBER(1)",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_MATTER_CLIENT_ID",
            table: "PREBILL_MATTER",
            column: "CLIENT_ID");

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_MATTER_RESPONSIBLE_PARTNER_ID",
            table: "PREBILL_MATTER",
            column: "RESPONSIBLE_PARTNER_ID");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_PREBILL_MATTER_CLIENT_ID",
            table: "PREBILL_MATTER");

        migrationBuilder.DropIndex(
            name: "IX_PREBILL_MATTER_RESPONSIBLE_PARTNER_ID",
            table: "PREBILL_MATTER");

        migrationBuilder.DropColumn(
            name: "CLIENT_CODE",
            table: "PREBILL_MATTER");

        migrationBuilder.DropColumn(
            name: "CLIENT_ID",
            table: "PREBILL_MATTER");

        migrationBuilder.DropColumn(
            name: "CLIENT_NAME",
            table: "PREBILL_MATTER");

        migrationBuilder.DropColumn(
            name: "MATTER_CODE",
            table: "PREBILL_MATTER");

        migrationBuilder.DropColumn(
            name: "MATTER_TITLE",
            table: "PREBILL_MATTER");

        migrationBuilder.DropColumn(
            name: "RESPONSIBLE_PARTNER_ID",
            table: "PREBILL_MATTER");

        migrationBuilder.DropColumn(
            name: "RESPONSIBLE_PARTNER_NAME",
            table: "PREBILL_MATTER");

        migrationBuilder.DropColumn(
            name: "REVIEWER_NAME",
            table: "PREBILL_MATTER");

        migrationBuilder.DropColumn(
            name: "SECTION_NAMES",
            table: "PREBILL");
    }
}
