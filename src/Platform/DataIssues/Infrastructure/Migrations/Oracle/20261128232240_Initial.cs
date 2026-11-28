using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.DataIssues.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class Initial : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "DATA_ISSUE",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                ENTITY = table.Column<string>(type: "NVARCHAR2(40)", maxLength: 40, nullable: false),
                RECORD_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                CODE = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: false),
                STATUS = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                ORIGIN = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                LEGACY_ID = table.Column<string>(type: "NVARCHAR2(400)", maxLength: 400, nullable: true),
                LEGACY_VALUE = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: true),
                RAISED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                CLOSED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                CLOSED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                NOTE = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DATA_ISSUE", x => x.ID);
                table.CheckConstraint("CK_DATA_ISSUE_STATUS", "STATUS IN ('Open', 'Resolved', 'Accepted')");
            });

        migrationBuilder.CreateIndex(
            name: "IX_DATA_ISSUE_ENTITY_RECORD_ID_CODE",
            table: "DATA_ISSUE",
            columns: new[] { "ENTITY", "RECORD_ID", "CODE" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_DATA_ISSUE_STATUS_ENTITY_CODE",
            table: "DATA_ISSUE",
            columns: new[] { "STATUS", "ENTITY", "CODE" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "DATA_ISSUE");
    }
}
