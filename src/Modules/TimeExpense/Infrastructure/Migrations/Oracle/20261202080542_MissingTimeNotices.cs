using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class MissingTimeNotices : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "MISSING_TIME_NOTICE",
            columns: table => new
            {
                LOGIN = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                KIND = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                DAY = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                SENT_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MISSING_TIME_NOTICE", x => new { x.DAY, x.KIND, x.LOGIN });
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "MISSING_TIME_NOTICE");
    }
}
