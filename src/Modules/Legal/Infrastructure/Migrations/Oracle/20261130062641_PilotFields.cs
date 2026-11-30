using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class PilotFields : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "OFFICE_ID",
            table: "MATTER",
            type: "RAW(16)",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "ORIGINATING_PROFESSIONAL_ID",
            table: "MATTER",
            type: "RAW(16)",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "PRACTICE_AREA_ID",
            table: "MATTER",
            type: "RAW(16)",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "PRACTICE_SUBAREA_ID",
            table: "MATTER",
            type: "RAW(16)",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "REQUESTING_PROFESSIONAL_ID",
            table: "MATTER",
            type: "RAW(16)",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "RESPONSIBLE_PROFESSIONAL_ID",
            table: "MATTER",
            type: "RAW(16)",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "REVIEWER_PROFESSIONAL_ID",
            table: "MATTER",
            type: "RAW(16)",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "CLIENT_GROUP_ID",
            table: "CLIENT",
            type: "RAW(16)",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "RESPONSIBLE_PROFESSIONAL_ID",
            table: "CLIENT",
            type: "RAW(16)",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_MATTER_OFFICE_ID",
            table: "MATTER",
            column: "OFFICE_ID");

        migrationBuilder.CreateIndex(
            name: "IX_MATTER_ORIGINATING_PROFESSIONAL_ID",
            table: "MATTER",
            column: "ORIGINATING_PROFESSIONAL_ID");

        migrationBuilder.CreateIndex(
            name: "IX_MATTER_PRACTICE_AREA_ID",
            table: "MATTER",
            column: "PRACTICE_AREA_ID");

        migrationBuilder.CreateIndex(
            name: "IX_MATTER_PRACTICE_SUBAREA_ID",
            table: "MATTER",
            column: "PRACTICE_SUBAREA_ID");

        migrationBuilder.CreateIndex(
            name: "IX_MATTER_REQUESTING_PROFESSIONAL_ID",
            table: "MATTER",
            column: "REQUESTING_PROFESSIONAL_ID");

        migrationBuilder.CreateIndex(
            name: "IX_MATTER_RESPONSIBLE_PROFESSIONAL_ID",
            table: "MATTER",
            column: "RESPONSIBLE_PROFESSIONAL_ID");

        migrationBuilder.CreateIndex(
            name: "IX_MATTER_REVIEWER_PROFESSIONAL_ID",
            table: "MATTER",
            column: "REVIEWER_PROFESSIONAL_ID");

        migrationBuilder.CreateIndex(
            name: "IX_CLIENT_CLIENT_GROUP_ID",
            table: "CLIENT",
            column: "CLIENT_GROUP_ID");

        migrationBuilder.CreateIndex(
            name: "IX_CLIENT_RESPONSIBLE_PROFESSIONAL_ID",
            table: "CLIENT",
            column: "RESPONSIBLE_PROFESSIONAL_ID");

        migrationBuilder.AddForeignKey(
            name: "FK_CLIENT_CLIENT_GROUPS_CLIENT_GROUP_ID",
            table: "CLIENT",
            column: "CLIENT_GROUP_ID",
            principalTable: "CLIENT_GROUP",
            principalColumn: "ID",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_MATTER_OFFICES_OFFICE_ID",
            table: "MATTER",
            column: "OFFICE_ID",
            principalTable: "OFFICE",
            principalColumn: "ID",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_MATTER_PRACTICE_AREAS_PRACTICE_AREA_ID",
            table: "MATTER",
            column: "PRACTICE_AREA_ID",
            principalTable: "PRACTICE_AREA",
            principalColumn: "ID",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_MATTER_PRACTICE_SUBAREAS_PRACTICE_SUBAREA_ID",
            table: "MATTER",
            column: "PRACTICE_SUBAREA_ID",
            principalTable: "PRACTICE_SUBAREA",
            principalColumn: "ID",
            onDelete: ReferentialAction.Restrict);

        // Oracle leaves rows whose key is all NULL out of a B-tree index: (column, 0) also covers the lists' empty filter.
        migrationBuilder.Sql("CREATE INDEX IX_CLIENT_RESPONSIBLE_PROFESSIONAL_ID_NULL ON CLIENT (RESPONSIBLE_PROFESSIONAL_ID, 0)");
        migrationBuilder.Sql("CREATE INDEX IX_CLIENT_CLIENT_GROUP_ID_NULL ON CLIENT (CLIENT_GROUP_ID, 0)");
        migrationBuilder.Sql("CREATE INDEX IX_MATTER_RESPONSIBLE_PROFESSIONAL_ID_NULL ON MATTER (RESPONSIBLE_PROFESSIONAL_ID, 0)");
        migrationBuilder.Sql("CREATE INDEX IX_MATTER_REQUESTING_PROFESSIONAL_ID_NULL ON MATTER (REQUESTING_PROFESSIONAL_ID, 0)");
        migrationBuilder.Sql("CREATE INDEX IX_MATTER_ORIGINATING_PROFESSIONAL_ID_NULL ON MATTER (ORIGINATING_PROFESSIONAL_ID, 0)");
        migrationBuilder.Sql("CREATE INDEX IX_MATTER_REVIEWER_PROFESSIONAL_ID_NULL ON MATTER (REVIEWER_PROFESSIONAL_ID, 0)");
        migrationBuilder.Sql("CREATE INDEX IX_MATTER_OFFICE_ID_NULL ON MATTER (OFFICE_ID, 0)");
        migrationBuilder.Sql("CREATE INDEX IX_MATTER_PRACTICE_AREA_ID_NULL ON MATTER (PRACTICE_AREA_ID, 0)");
        migrationBuilder.Sql("CREATE INDEX IX_MATTER_PRACTICE_SUBAREA_ID_NULL ON MATTER (PRACTICE_SUBAREA_ID, 0)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Time & Expense's foreign keys on these columns (ADR-0051), guarded so either rollback order works.
        migrationBuilder.Sql("BEGIN EXECUTE IMMEDIATE 'ALTER TABLE CLIENT DROP CONSTRAINT FK_CLIENT_RESPONSIBLE_PROFESSIONAL'; EXCEPTION WHEN OTHERS THEN IF SQLCODE != -2443 THEN RAISE; END IF; END;");
        migrationBuilder.Sql("BEGIN EXECUTE IMMEDIATE 'ALTER TABLE MATTER DROP CONSTRAINT FK_MATTER_RESPONSIBLE_PROFESSIONAL'; EXCEPTION WHEN OTHERS THEN IF SQLCODE != -2443 THEN RAISE; END IF; END;");
        migrationBuilder.Sql("BEGIN EXECUTE IMMEDIATE 'ALTER TABLE MATTER DROP CONSTRAINT FK_MATTER_REQUESTING_PROFESSIONAL'; EXCEPTION WHEN OTHERS THEN IF SQLCODE != -2443 THEN RAISE; END IF; END;");
        migrationBuilder.Sql("BEGIN EXECUTE IMMEDIATE 'ALTER TABLE MATTER DROP CONSTRAINT FK_MATTER_ORIGINATING_PROFESSIONAL'; EXCEPTION WHEN OTHERS THEN IF SQLCODE != -2443 THEN RAISE; END IF; END;");
        migrationBuilder.Sql("BEGIN EXECUTE IMMEDIATE 'ALTER TABLE MATTER DROP CONSTRAINT FK_MATTER_REVIEWER_PROFESSIONAL'; EXCEPTION WHEN OTHERS THEN IF SQLCODE != -2443 THEN RAISE; END IF; END;");
        migrationBuilder.Sql("DROP INDEX IX_CLIENT_RESPONSIBLE_PROFESSIONAL_ID_NULL");
        migrationBuilder.Sql("DROP INDEX IX_CLIENT_CLIENT_GROUP_ID_NULL");
        migrationBuilder.Sql("DROP INDEX IX_MATTER_RESPONSIBLE_PROFESSIONAL_ID_NULL");
        migrationBuilder.Sql("DROP INDEX IX_MATTER_REQUESTING_PROFESSIONAL_ID_NULL");
        migrationBuilder.Sql("DROP INDEX IX_MATTER_ORIGINATING_PROFESSIONAL_ID_NULL");
        migrationBuilder.Sql("DROP INDEX IX_MATTER_REVIEWER_PROFESSIONAL_ID_NULL");
        migrationBuilder.Sql("DROP INDEX IX_MATTER_OFFICE_ID_NULL");
        migrationBuilder.Sql("DROP INDEX IX_MATTER_PRACTICE_AREA_ID_NULL");
        migrationBuilder.Sql("DROP INDEX IX_MATTER_PRACTICE_SUBAREA_ID_NULL");

        migrationBuilder.DropForeignKey(
            name: "FK_CLIENT_CLIENT_GROUPS_CLIENT_GROUP_ID",
            table: "CLIENT");

        migrationBuilder.DropForeignKey(
            name: "FK_MATTER_OFFICES_OFFICE_ID",
            table: "MATTER");

        migrationBuilder.DropForeignKey(
            name: "FK_MATTER_PRACTICE_AREAS_PRACTICE_AREA_ID",
            table: "MATTER");

        migrationBuilder.DropForeignKey(
            name: "FK_MATTER_PRACTICE_SUBAREAS_PRACTICE_SUBAREA_ID",
            table: "MATTER");

        migrationBuilder.DropIndex(
            name: "IX_MATTER_OFFICE_ID",
            table: "MATTER");

        migrationBuilder.DropIndex(
            name: "IX_MATTER_ORIGINATING_PROFESSIONAL_ID",
            table: "MATTER");

        migrationBuilder.DropIndex(
            name: "IX_MATTER_PRACTICE_AREA_ID",
            table: "MATTER");

        migrationBuilder.DropIndex(
            name: "IX_MATTER_PRACTICE_SUBAREA_ID",
            table: "MATTER");

        migrationBuilder.DropIndex(
            name: "IX_MATTER_REQUESTING_PROFESSIONAL_ID",
            table: "MATTER");

        migrationBuilder.DropIndex(
            name: "IX_MATTER_RESPONSIBLE_PROFESSIONAL_ID",
            table: "MATTER");

        migrationBuilder.DropIndex(
            name: "IX_MATTER_REVIEWER_PROFESSIONAL_ID",
            table: "MATTER");

        migrationBuilder.DropIndex(
            name: "IX_CLIENT_CLIENT_GROUP_ID",
            table: "CLIENT");

        migrationBuilder.DropIndex(
            name: "IX_CLIENT_RESPONSIBLE_PROFESSIONAL_ID",
            table: "CLIENT");

        migrationBuilder.DropColumn(
            name: "OFFICE_ID",
            table: "MATTER");

        migrationBuilder.DropColumn(
            name: "ORIGINATING_PROFESSIONAL_ID",
            table: "MATTER");

        migrationBuilder.DropColumn(
            name: "PRACTICE_AREA_ID",
            table: "MATTER");

        migrationBuilder.DropColumn(
            name: "PRACTICE_SUBAREA_ID",
            table: "MATTER");

        migrationBuilder.DropColumn(
            name: "REQUESTING_PROFESSIONAL_ID",
            table: "MATTER");

        migrationBuilder.DropColumn(
            name: "RESPONSIBLE_PROFESSIONAL_ID",
            table: "MATTER");

        migrationBuilder.DropColumn(
            name: "REVIEWER_PROFESSIONAL_ID",
            table: "MATTER");

        migrationBuilder.DropColumn(
            name: "CLIENT_GROUP_ID",
            table: "CLIENT");

        migrationBuilder.DropColumn(
            name: "RESPONSIBLE_PROFESSIONAL_ID",
            table: "CLIENT");
    }
}
