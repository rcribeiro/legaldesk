using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class TimeApproval : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Time Approval (ADR-0042 §5): every existing entry is Pending; the default makes adding the column a metadata change.
        migrationBuilder.DropCheckConstraint(
            name: "CK_TIME_ENTRY_CUTOFF_USE_BYPASS",
            table: "TIME_ENTRY_CUTOFF_USE");

        migrationBuilder.AddColumn<string>(
            name: "APPROVAL_RESPONSE",
            table: "TIME_ENTRY",
            type: "NVARCHAR2(2000)",
            maxLength: 2000,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "APPROVAL_STATUS",
            table: "TIME_ENTRY",
            type: "NVARCHAR2(10)",
            maxLength: 10,
            nullable: false,
            defaultValue: "Pending");

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "APPROVED_AT",
            table: "TIME_ENTRY",
            type: "TIMESTAMP(7) WITH TIME ZONE",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "APPROVED_BY",
            table: "TIME_ENTRY",
            type: "NVARCHAR2(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "REJECTED_AT",
            table: "TIME_ENTRY",
            type: "TIMESTAMP(7) WITH TIME ZONE",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "REJECTED_BY",
            table: "TIME_ENTRY",
            type: "NVARCHAR2(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "REJECTION_NOTE",
            table: "TIME_ENTRY",
            type: "NVARCHAR2(2000)",
            maxLength: 2000,
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "RESUBMITTED_AT",
            table: "TIME_ENTRY",
            type: "TIMESTAMP(7) WITH TIME ZONE",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "REJECTION_REASON",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                NAME = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                NAME_SEARCH = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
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
                table.PrimaryKey("PK_REJECTION_REASON", x => x.ID);
            });

        migrationBuilder.CreateTable(
            name: "TIME_ENTRY_APPROVAL_HISTORY",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                TIME_ENTRY_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                ACTION = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                STATUS = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: false),
                REASONS = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: true),
                CHANGE_TEXT = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: true),
                CHANGED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CHANGED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TIME_ENTRY_APPROVAL_HISTORY", x => x.ID);
                table.CheckConstraint("CK_TIME_ENTRY_APPROVAL_HISTORY_STATUS", "STATUS IN ('Pending', 'Approved', 'Rejected')");
            });

        migrationBuilder.CreateTable(
            name: "TIME_ENTRY_REJECTION_REASON",
            columns: table => new
            {
                TIME_ENTRY_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                REJECTION_REASON_ID = table.Column<Guid>(type: "RAW(16)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TIME_ENTRY_REJECTION_REASON", x => new { x.TIME_ENTRY_ID, x.REJECTION_REASON_ID });
                table.ForeignKey(
                    name: "FK_TIME_ENTRY_REJECTION_REASON_REJECTION_REASON_REJECTION_REASON_ID",
                    column: x => x.REJECTION_REASON_ID,
                    principalTable: "REJECTION_REASON",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_TIME_ENTRY_REJECTION_REASON_TIME_ENTRY_TIME_ENTRY_ID",
                    column: x => x.TIME_ENTRY_ID,
                    principalTable: "TIME_ENTRY",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.AddCheckConstraint(
            name: "CK_TIME_ENTRY_CUTOFF_USE_BYPASS",
            table: "TIME_ENTRY_CUTOFF_USE",
            sql: "BYPASS IN ('Unlock', 'ReclassificationWindow', 'Permission', 'GraceWindow')");

        migrationBuilder.CreateIndex(
            name: "IX_TIME_ENTRY_APPROVAL_STATUS_WORKED_ON_CREATED_AT_ID",
            table: "TIME_ENTRY",
            columns: new[] { "APPROVAL_STATUS", "WORKED_ON", "CREATED_AT", "ID" });

        migrationBuilder.AddCheckConstraint(
            name: "CK_TIME_ENTRY_APPROVAL_STATUS",
            table: "TIME_ENTRY",
            sql: "APPROVAL_STATUS IN ('Pending', 'Approved', 'Rejected')");

        migrationBuilder.CreateIndex(
            name: "IX_REJECTION_REASON_LEGACY_SOURCE_LEGACY_ID",
            table: "REJECTION_REASON",
            columns: new[] { "LEGACY_SOURCE", "LEGACY_ID" },
            unique: true,
            filter: "\"LEGACY_SOURCE\" IS NOT NULL AND \"LEGACY_ID\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_TIME_ENTRY_APPROVAL_HISTORY_TIME_ENTRY_ID_CHANGED_AT",
            table: "TIME_ENTRY_APPROVAL_HISTORY",
            columns: new[] { "TIME_ENTRY_ID", "CHANGED_AT" });

        migrationBuilder.CreateIndex(
            name: "IX_TIME_ENTRY_REJECTION_REASON_REJECTION_REASON_ID",
            table: "TIME_ENTRY_REJECTION_REASON",
            column: "REJECTION_REASON_ID");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "TIME_ENTRY_APPROVAL_HISTORY");

        migrationBuilder.DropTable(
            name: "TIME_ENTRY_REJECTION_REASON");

        migrationBuilder.DropTable(
            name: "REJECTION_REASON");

        migrationBuilder.DropCheckConstraint(
            name: "CK_TIME_ENTRY_CUTOFF_USE_BYPASS",
            table: "TIME_ENTRY_CUTOFF_USE");

        migrationBuilder.DropIndex(
            name: "IX_TIME_ENTRY_APPROVAL_STATUS_WORKED_ON_CREATED_AT_ID",
            table: "TIME_ENTRY");

        migrationBuilder.DropCheckConstraint(
            name: "CK_TIME_ENTRY_APPROVAL_STATUS",
            table: "TIME_ENTRY");

        migrationBuilder.DropColumn(
            name: "APPROVAL_RESPONSE",
            table: "TIME_ENTRY");

        migrationBuilder.DropColumn(
            name: "APPROVAL_STATUS",
            table: "TIME_ENTRY");

        migrationBuilder.DropColumn(
            name: "APPROVED_AT",
            table: "TIME_ENTRY");

        migrationBuilder.DropColumn(
            name: "APPROVED_BY",
            table: "TIME_ENTRY");

        migrationBuilder.DropColumn(
            name: "REJECTED_AT",
            table: "TIME_ENTRY");

        migrationBuilder.DropColumn(
            name: "REJECTED_BY",
            table: "TIME_ENTRY");

        migrationBuilder.DropColumn(
            name: "REJECTION_NOTE",
            table: "TIME_ENTRY");

        migrationBuilder.DropColumn(
            name: "RESUBMITTED_AT",
            table: "TIME_ENTRY");

        migrationBuilder.AddCheckConstraint(
            name: "CK_TIME_ENTRY_CUTOFF_USE_BYPASS",
            table: "TIME_ENTRY_CUTOFF_USE",
            sql: "BYPASS IN ('Unlock', 'ReclassificationWindow', 'Permission')");
    }
}
