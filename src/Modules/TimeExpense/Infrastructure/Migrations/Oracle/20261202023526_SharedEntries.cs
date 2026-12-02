using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class SharedEntries : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "SHARED_ENTRY",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                SOURCE_ENTRY_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                COLLEAGUE_PROFESSIONAL_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                STATUS = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                SYNC_TIME = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                SYNC_NARRATIVE = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                COLLEAGUE_ENTRY_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                COLLEAGUE_ENTRY_VERSION = table.Column<int>(type: "NUMBER(10)", nullable: true),
                OFFERED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                OFFERED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                ANSWERED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                ANSWERED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                REJECTION_NOTE = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: true),
                LEGACY_SOURCE = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true),
                LEGACY_ID = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SHARED_ENTRY", x => x.ID);
                table.CheckConstraint("CK_SHARED_ENTRY_STATUS", "STATUS IN ('Pending', 'Accepted', 'Rejected', 'Withdrawn')");
                table.ForeignKey(
                    name: "FK_SHARED_ENTRY_PROFESSIONAL_COLLEAGUE_PROFESSIONAL_ID",
                    column: x => x.COLLEAGUE_PROFESSIONAL_ID,
                    principalTable: "PROFESSIONAL",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_SHARED_ENTRY_COLLEAGUE_ENTRY_ID",
            table: "SHARED_ENTRY",
            column: "COLLEAGUE_ENTRY_ID");

        migrationBuilder.CreateIndex(
            name: "IX_SHARED_ENTRY_COLLEAGUE_PROFESSIONAL_ID_STATUS_OFFERED_AT_ID",
            table: "SHARED_ENTRY",
            columns: new[] { "COLLEAGUE_PROFESSIONAL_ID", "STATUS", "OFFERED_AT", "ID" });

        migrationBuilder.CreateIndex(
            name: "IX_SHARED_ENTRY_LEGACY_SOURCE_LEGACY_ID",
            table: "SHARED_ENTRY",
            columns: new[] { "LEGACY_SOURCE", "LEGACY_ID" },
            unique: true,
            filter: "\"LEGACY_SOURCE\" IS NOT NULL AND \"LEGACY_ID\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_SHARED_ENTRY_SOURCE_ENTRY_ID_COLLEAGUE_PROFESSIONAL_ID",
            table: "SHARED_ENTRY",
            columns: new[] { "SOURCE_ENTRY_ID", "COLLEAGUE_PROFESSIONAL_ID" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "SHARED_ENTRY");
    }
}
