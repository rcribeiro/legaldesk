using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class TimeEntries : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ACTIVITY_TYPE",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                NAME = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                ACTIVE = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                LEGACY_SOURCE = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true),
                LEGACY_ID = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                CREATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CREATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                UPDATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                UPDATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ACTIVITY_TYPE", x => x.ID);
            });

        migrationBuilder.CreateTable(
            name: "TIME_ENTRY",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PROFESSIONAL_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                BILLED_AS_PROFESSIONAL_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                MATTER_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                ACTIVITY_TYPE_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                WORKED_ON = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                DURATION_MINUTES = table.Column<int>(type: "NUMBER(10)", nullable: false),
                NARRATIVE = table.Column<string>(type: "NCLOB", maxLength: 4000, nullable: true),
                NOTE = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: true),
                BILLABLE = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                BILLING_STATUS = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                REVIEWED = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                ON_PRE_BILL = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                LEGACY_SOURCE = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true),
                LEGACY_ID = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                CREATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CREATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                UPDATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                UPDATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                OPEN_DATA_ISSUES = table.Column<int>(type: "NUMBER(10)", nullable: false),
                VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TIME_ENTRY", x => x.ID);
                table.CheckConstraint("CK_TIME_ENTRY_BILLING_STATUS", "BILLING_STATUS IN ('Unbilled', 'Billed', 'WrittenOff')");
                table.CheckConstraint("CK_TIME_ENTRY_DURATION_MINUTES", "DURATION_MINUTES BETWEEN 0 AND 1440");
                table.ForeignKey(
                    name: "FK_TIME_ENTRY_ACTIVITY_TYPE_ACTIVITY_TYPE_ID",
                    column: x => x.ACTIVITY_TYPE_ID,
                    principalTable: "ACTIVITY_TYPE",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_TIME_ENTRY_PROFESSIONAL_BILLED_AS_PROFESSIONAL_ID",
                    column: x => x.BILLED_AS_PROFESSIONAL_ID,
                    principalTable: "PROFESSIONAL",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_TIME_ENTRY_PROFESSIONAL_PROFESSIONAL_ID",
                    column: x => x.PROFESSIONAL_ID,
                    principalTable: "PROFESSIONAL",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ACTIVITY_TYPE_LEGACY_SOURCE_LEGACY_ID",
            table: "ACTIVITY_TYPE",
            columns: new[] { "LEGACY_SOURCE", "LEGACY_ID" },
            unique: true,
            filter: "\"LEGACY_SOURCE\" IS NOT NULL AND \"LEGACY_ID\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_TIME_ENTRY_ACTIVITY_TYPE_ID",
            table: "TIME_ENTRY",
            column: "ACTIVITY_TYPE_ID");

        migrationBuilder.CreateIndex(
            name: "IX_TIME_ENTRY_BILLED_AS_PROFESSIONAL_ID",
            table: "TIME_ENTRY",
            column: "BILLED_AS_PROFESSIONAL_ID");

        migrationBuilder.CreateIndex(
            name: "IX_TIME_ENTRY_LEGACY_SOURCE_LEGACY_ID",
            table: "TIME_ENTRY",
            columns: new[] { "LEGACY_SOURCE", "LEGACY_ID" },
            unique: true,
            filter: "\"LEGACY_SOURCE\" IS NOT NULL AND \"LEGACY_ID\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_TIME_ENTRY_MATTER_ID_WORKED_ON",
            table: "TIME_ENTRY",
            columns: new[] { "MATTER_ID", "WORKED_ON" });

        migrationBuilder.CreateIndex(
            name: "IX_TIME_ENTRY_PROFESSIONAL_ID_WORKED_ON",
            table: "TIME_ENTRY",
            columns: new[] { "PROFESSIONAL_ID", "WORKED_ON" });

        // A Time Entry is recorded against a Matter in Legal: a cross-module foreign key (ADR-0031). Legal is migrated first. Oracle has no ON DELETE RESTRICT: its default (NO ACTION) refuses the delete the same way.
        migrationBuilder.Sql("ALTER TABLE TIME_ENTRY ADD CONSTRAINT FK_TIME_ENTRY_MATTER FOREIGN KEY (MATTER_ID) REFERENCES MATTER (ID)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("ALTER TABLE TIME_ENTRY DROP CONSTRAINT FK_TIME_ENTRY_MATTER");

        migrationBuilder.DropTable(
            name: "TIME_ENTRY");

        migrationBuilder.DropTable(
            name: "ACTIVITY_TYPE");
    }
}
