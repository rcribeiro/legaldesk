using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Calendar.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class CalendarReminders : Microsoft.EntityFrameworkCore.Migrations.Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CALENDAR_REMINDER",
            columns: table => new
            {
                REMINDER_YEAR = table.Column<int>(type: "NUMBER(10)", nullable: false),
                ADDED = table.Column<int>(type: "NUMBER(10)", nullable: false),
                REMINDED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CALENDAR_REMINDER", x => x.REMINDER_YEAR);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "CALENDAR_REMINDER");
    }
}
