using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class PeriodOfficeAndPracticeGroup : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "OFFICE_ID",
            table: "PROFESSIONAL_PERIOD",
            type: "RAW(16)",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "PRACTICE_GROUP_ID",
            table: "PROFESSIONAL_PERIOD",
            type: "RAW(16)",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_PROFESSIONAL_PERIOD_OFFICE_ID",
            table: "PROFESSIONAL_PERIOD",
            column: "OFFICE_ID");

        migrationBuilder.CreateIndex(
            name: "IX_PROFESSIONAL_PERIOD_PRACTICE_GROUP_ID",
            table: "PROFESSIONAL_PERIOD",
            column: "PRACTICE_GROUP_ID");

        // Legal's Reference Lists (ADR-0031): Legal is migrated first, and entries are never deleted.
        migrationBuilder.Sql("ALTER TABLE PROFESSIONAL_PERIOD ADD CONSTRAINT FK_PROFESSIONAL_PERIOD_OFFICE FOREIGN KEY (OFFICE_ID) REFERENCES OFFICE (ID)");
        migrationBuilder.Sql("ALTER TABLE PROFESSIONAL_PERIOD ADD CONSTRAINT FK_PROFESSIONAL_PERIOD_PRACTICE_GROUP FOREIGN KEY (PRACTICE_GROUP_ID) REFERENCES PRACTICE_GROUP (ID)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Guarded: Legal's ReferenceLists rollback may have dropped them already (either order works).
        migrationBuilder.Sql("BEGIN EXECUTE IMMEDIATE 'ALTER TABLE PROFESSIONAL_PERIOD DROP CONSTRAINT FK_PROFESSIONAL_PERIOD_OFFICE'; EXCEPTION WHEN OTHERS THEN IF SQLCODE != -2443 THEN RAISE; END IF; END;");
        migrationBuilder.Sql("BEGIN EXECUTE IMMEDIATE 'ALTER TABLE PROFESSIONAL_PERIOD DROP CONSTRAINT FK_PROFESSIONAL_PERIOD_PRACTICE_GROUP'; EXCEPTION WHEN OTHERS THEN IF SQLCODE != -2443 THEN RAISE; END IF; END;");


        migrationBuilder.DropIndex(
            name: "IX_PROFESSIONAL_PERIOD_OFFICE_ID",
            table: "PROFESSIONAL_PERIOD");

        migrationBuilder.DropIndex(
            name: "IX_PROFESSIONAL_PERIOD_PRACTICE_GROUP_ID",
            table: "PROFESSIONAL_PERIOD");

        migrationBuilder.DropColumn(
            name: "OFFICE_ID",
            table: "PROFESSIONAL_PERIOD");

        migrationBuilder.DropColumn(
            name: "PRACTICE_GROUP_ID",
            table: "PROFESSIONAL_PERIOD");
    }
}
