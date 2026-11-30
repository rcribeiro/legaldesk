using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class WorkGroups : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "WORK_GROUP",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                NAME = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                NAME_SEARCH = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                ACTIVE = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                FOR_TIME_ENTRIES = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                FOR_EXPENSES = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                FOR_AGENDA = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                FOR_DEADLINES = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                FOR_VACATION = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                FOR_HR = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                FOR_LEGAL_TEAM = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                MEMBERS_RECORD = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                MEMBERS_CHANGE = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                MEMBERS_DELETE = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                LEADERS_SEE_LEADERS = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                LEADERS_RECORD = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                LEADERS_CHANGE = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                LEADERS_DELETE = table.Column<bool>(type: "NUMBER(1)", nullable: false),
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
                table.PrimaryKey("PK_WORK_GROUP", x => x.ID);
            });

        migrationBuilder.CreateTable(
            name: "WORK_GROUP_HISTORY",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                WORK_GROUP_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                CHANGE_TEXT = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: false),
                CHANGED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CHANGED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WORK_GROUP_HISTORY", x => x.ID);
                table.ForeignKey(
                    name: "FK_WORK_GROUP_HISTORY_WORK_GROUP_WORK_GROUP_ID",
                    column: x => x.WORK_GROUP_ID,
                    principalTable: "WORK_GROUP",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "WORK_GROUP_MEMBER",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PROFESSIONAL_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                ROLE = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: false),
                JOINED_ON = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                LEFT_ON = table.Column<string>(type: "NVARCHAR2(10)", nullable: true),
                WORK_GROUP_ID = table.Column<Guid>(type: "RAW(16)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WORK_GROUP_MEMBER", x => x.ID);
                table.CheckConstraint("CK_WORK_GROUP_MEMBER_ROLE", "ROLE IN ('Leader', 'Member')");
                table.ForeignKey(
                    name: "FK_WORK_GROUP_MEMBER_PROFESSIONAL_PROFESSIONAL_ID",
                    column: x => x.PROFESSIONAL_ID,
                    principalTable: "PROFESSIONAL",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_WORK_GROUP_MEMBER_WORK_GROUP_WORK_GROUP_ID",
                    column: x => x.WORK_GROUP_ID,
                    principalTable: "WORK_GROUP",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_WORK_GROUP_LEGACY_SOURCE_LEGACY_ID",
            table: "WORK_GROUP",
            columns: new[] { "LEGACY_SOURCE", "LEGACY_ID" },
            unique: true,
            filter: "\"LEGACY_SOURCE\" IS NOT NULL AND \"LEGACY_ID\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_WORK_GROUP_HISTORY_WORK_GROUP_ID_CHANGED_AT",
            table: "WORK_GROUP_HISTORY",
            columns: new[] { "WORK_GROUP_ID", "CHANGED_AT" });

        migrationBuilder.CreateIndex(
            name: "IX_WORK_GROUP_MEMBER_PROFESSIONAL_ID",
            table: "WORK_GROUP_MEMBER",
            column: "PROFESSIONAL_ID");

        migrationBuilder.CreateIndex(
            name: "IX_WORK_GROUP_MEMBER_WORK_GROUP_ID",
            table: "WORK_GROUP_MEMBER",
            column: "WORK_GROUP_ID");

        // Integrity only (ADR-0003): a native group's name is unique ignoring case and accents (migrated groups keep LegalDesk 12's
        // duplicates, ADR-0028), and a Professional has at most one current membership per group.
        migrationBuilder.Sql("CREATE UNIQUE INDEX UX_WORK_GROUP_NATIVE_NAME ON WORK_GROUP (CASE WHEN LEGACY_SOURCE IS NULL THEN NAME_SEARCH END)");
        migrationBuilder.Sql("CREATE UNIQUE INDEX UX_WORK_GROUP_MEMBER_CURRENT ON WORK_GROUP_MEMBER (CASE WHEN LEFT_ON IS NULL THEN WORK_GROUP_ID END, CASE WHEN LEFT_ON IS NULL THEN PROFESSIONAL_ID END)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP INDEX UX_WORK_GROUP_NATIVE_NAME");
        migrationBuilder.Sql("DROP INDEX UX_WORK_GROUP_MEMBER_CURRENT");

        migrationBuilder.DropTable(
            name: "WORK_GROUP_HISTORY");

        migrationBuilder.DropTable(
            name: "WORK_GROUP_MEMBER");

        migrationBuilder.DropTable(
            name: "WORK_GROUP");
    }
}
