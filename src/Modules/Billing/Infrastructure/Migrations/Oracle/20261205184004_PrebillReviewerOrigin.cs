using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class PrebillReviewerOrigin : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "REVIEWER_ORIGIN",
            table: "PREBILL_MATTER",
            type: "NVARCHAR2(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: "None");

        migrationBuilder.AddColumn<int>(
            name: "SECTIONS_WITHOUT_REVIEWER",
            table: "PREBILL_BATCH_UNIT",
            type: "NUMBER(10)",
            nullable: false,
            defaultValue: 0);

        // Sections generated before ADR-0060 took their flow from the Matter route only: Matter when they have one, else None.
        migrationBuilder.Sql("UPDATE PREBILL_MATTER SET REVIEWER_ORIGIN = 'Matter' WHERE REVIEWER_FLOW IS NOT NULL");

        migrationBuilder.AddCheckConstraint(
            name: "CK_PREBILL_MATTER_REVIEWER_ORIGIN",
            table: "PREBILL_MATTER",
            sql: "REVIEWER_ORIGIN IN ('Matter', 'ParentMatter', 'Arrangement', 'Client', 'FirmDefault', 'None')");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_PREBILL_MATTER_REVIEWER_ORIGIN",
            table: "PREBILL_MATTER");

        migrationBuilder.DropColumn(
            name: "REVIEWER_ORIGIN",
            table: "PREBILL_MATTER");

        migrationBuilder.DropColumn(
            name: "SECTIONS_WITHOUT_REVIEWER",
            table: "PREBILL_BATCH_UNIT");
    }
}
