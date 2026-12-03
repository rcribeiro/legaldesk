using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class PrebillSectionReview : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_PREBILL_EVENT_KIND",
            table: "PREBILL_EVENT");

        migrationBuilder.DropCheckConstraint(
            name: "CK_PREBILL_STATE",
            table: "PREBILL");

        // Plain DDL: the provider's AlterColumn misses a Tenant schema reached through CURRENT_SCHEMA (see PrebillStoredLayers). The index
        // on STATE goes first and comes back after: Oracle refuses to widen a column an index of its own makes functional (ORA-30556).
        migrationBuilder.DropIndex(name: "IX_PREBILL_STATE_GENERATED_AT_ID", table: "PREBILL");
        migrationBuilder.Sql("ALTER TABLE PREBILL MODIFY (STATE NVARCHAR2(30))");
        migrationBuilder.CreateIndex(name: "IX_PREBILL_STATE_GENERATED_AT_ID", table: "PREBILL", columns: new[] { "STATE", "GENERATED_AT", "ID" });

        migrationBuilder.AddColumn<int>(
            name: "OPEN_SECTIONS",
            table: "PREBILL_TOTALS",
            type: "NUMBER(10)",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "RESTRICTED_SECTIONS",
            table: "PREBILL_TOTALS",
            type: "NUMBER(10)",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "CONCLUDED_AT",
            table: "PREBILL_MATTER",
            type: "TIMESTAMP(7) WITH TIME ZONE",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "CONCLUDED_BY",
            table: "PREBILL_MATTER",
            type: "NVARCHAR2(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "RESTRICTION",
            table: "PREBILL_MATTER",
            type: "NVARCHAR2(2000)",
            maxLength: 2000,
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "RETURNED_AT",
            table: "PREBILL_MATTER",
            type: "TIMESTAMP(7) WITH TIME ZONE",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "RETURNED_BY",
            table: "PREBILL_MATTER",
            type: "NVARCHAR2(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "RETURN_INSTRUCTION",
            table: "PREBILL_MATTER",
            type: "NVARCHAR2(2000)",
            maxLength: 2000,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "REVIEWER_FLOW",
            table: "PREBILL_MATTER",
            type: "NVARCHAR2(1400)",
            maxLength: 1400,
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "REVIEWER_PROFESSIONAL_ID",
            table: "PREBILL_MATTER",
            type: "RAW(16)",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "REVIEWER_STEP",
            table: "PREBILL_MATTER",
            type: "NUMBER(10)",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<string>(
            name: "STATE",
            table: "PREBILL_MATTER",
            type: "NVARCHAR2(30)",
            maxLength: 30,
            nullable: false,
            defaultValue: "Pending");

        migrationBuilder.CreateTable(
            name: "PREBILL_REVIEWER",
            columns: table => new
            {
                PREBILL_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                MATTER_POSITION = table.Column<int>(type: "NUMBER(10)", nullable: false),
                PROFESSIONAL_ID = table.Column<Guid>(type: "RAW(16)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PREBILL_REVIEWER", x => new { x.PREBILL_ID, x.MATTER_POSITION, x.PROFESSIONAL_ID });
                table.ForeignKey(
                    name: "FK_PREBILL_REVIEWER_PREBILL_PREBILL_ID",
                    column: x => x.PREBILL_ID,
                    principalTable: "PREBILL",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_MATTER_PREBILL_ID_STATE",
            table: "PREBILL_MATTER",
            columns: new[] { "PREBILL_ID", "STATE" });

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_MATTER_REVIEWER_PROFESSIONAL_ID_STATE_PREBILL_ID",
            table: "PREBILL_MATTER",
            columns: new[] { "REVIEWER_PROFESSIONAL_ID", "STATE", "PREBILL_ID" });

        migrationBuilder.AddCheckConstraint(
            name: "CK_PREBILL_MATTER_STATE",
            table: "PREBILL_MATTER",
            sql: "STATE IN ('Pending', 'InReview', 'Returned', 'Concluded', 'ConcludedWithRestrictions')");

        migrationBuilder.AddCheckConstraint(
            name: "CK_PREBILL_EVENT_KIND",
            table: "PREBILL_EVENT",
            sql: "KIND IN ('Generated', 'ValuesChanged', 'Canceled', 'Instruction', 'SectionConcluded', 'SectionReopened', 'SectionReturned', 'ReviewerChanged', 'RolledUp')");

        migrationBuilder.AddCheckConstraint(
            name: "CK_PREBILL_STATE",
            table: "PREBILL",
            sql: "STATE IN ('InReview', 'Canceled', 'Reviewed', 'ReviewedWithRestrictions')");

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_REVIEWER_PROFESSIONAL_ID_PREBILL_ID",
            table: "PREBILL_REVIEWER",
            columns: new[] { "PROFESSIONAL_ID", "PREBILL_ID" });

        // Every Pre-bill's open-section counter and the built-in grants (prebill-review §3.3, §3.13).
        PrebillReviewPermissionsSql.Up(migrationBuilder, oracle: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        PrebillReviewPermissionsSql.Down(migrationBuilder, oracle: true);

        migrationBuilder.DropTable(
            name: "PREBILL_REVIEWER");

        migrationBuilder.DropIndex(
            name: "IX_PREBILL_MATTER_PREBILL_ID_STATE",
            table: "PREBILL_MATTER");

        migrationBuilder.DropIndex(
            name: "IX_PREBILL_MATTER_REVIEWER_PROFESSIONAL_ID_STATE_PREBILL_ID",
            table: "PREBILL_MATTER");

        migrationBuilder.DropCheckConstraint(
            name: "CK_PREBILL_MATTER_STATE",
            table: "PREBILL_MATTER");

        migrationBuilder.DropCheckConstraint(
            name: "CK_PREBILL_EVENT_KIND",
            table: "PREBILL_EVENT");

        migrationBuilder.DropCheckConstraint(
            name: "CK_PREBILL_STATE",
            table: "PREBILL");

        migrationBuilder.DropColumn(
            name: "OPEN_SECTIONS",
            table: "PREBILL_TOTALS");

        migrationBuilder.DropColumn(
            name: "RESTRICTED_SECTIONS",
            table: "PREBILL_TOTALS");

        migrationBuilder.DropColumn(
            name: "CONCLUDED_AT",
            table: "PREBILL_MATTER");

        migrationBuilder.DropColumn(
            name: "CONCLUDED_BY",
            table: "PREBILL_MATTER");

        migrationBuilder.DropColumn(
            name: "RESTRICTION",
            table: "PREBILL_MATTER");

        migrationBuilder.DropColumn(
            name: "RETURNED_AT",
            table: "PREBILL_MATTER");

        migrationBuilder.DropColumn(
            name: "RETURNED_BY",
            table: "PREBILL_MATTER");

        migrationBuilder.DropColumn(
            name: "RETURN_INSTRUCTION",
            table: "PREBILL_MATTER");

        migrationBuilder.DropColumn(
            name: "REVIEWER_FLOW",
            table: "PREBILL_MATTER");

        migrationBuilder.DropColumn(
            name: "REVIEWER_PROFESSIONAL_ID",
            table: "PREBILL_MATTER");

        migrationBuilder.DropColumn(
            name: "REVIEWER_STEP",
            table: "PREBILL_MATTER");

        migrationBuilder.DropColumn(
            name: "STATE",
            table: "PREBILL_MATTER");

        migrationBuilder.AddCheckConstraint(
            name: "CK_PREBILL_EVENT_KIND",
            table: "PREBILL_EVENT",
            sql: "KIND IN ('Generated', 'ValuesChanged', 'Canceled', 'Instruction')");

        migrationBuilder.AddCheckConstraint(
            name: "CK_PREBILL_STATE",
            table: "PREBILL",
            sql: "STATE IN ('InReview', 'Canceled')");

        migrationBuilder.DropIndex(name: "IX_PREBILL_STATE_GENERATED_AT_ID", table: "PREBILL");
        migrationBuilder.Sql("ALTER TABLE PREBILL MODIFY (STATE NVARCHAR2(20))");
        migrationBuilder.CreateIndex(name: "IX_PREBILL_STATE_GENERATED_AT_ID", table: "PREBILL", columns: new[] { "STATE", "GENERATED_AT", "ID" });
    }
}
