using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Configuration.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class UserPreferences : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "USER_PREFERENCE",
            columns: table => new
            {
                USER_NAME = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                PREFERENCE_NAME = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                PREFERENCE_VALUE = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: false),
                UPDATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_USER_PREFERENCE", x => new { x.USER_NAME, x.PREFERENCE_NAME });
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "USER_PREFERENCE");
    }
}
