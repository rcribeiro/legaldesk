using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Notifications.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class NotificationsInitial : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "NOTIFICATION",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                RECIPIENT = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                KIND = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: false),
                NOTICE_VALUES = table.Column<string>(type: "CLOB", nullable: false),
                LINK = table.Column<string>(type: "NVARCHAR2(500)", maxLength: 500, nullable: false),
                IN_APP = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                EMAIL = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                CREATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                READ_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                EMAIL_QUEUED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                EMAILED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_NOTIFICATION", x => x.ID);
                table.CheckConstraint("CK_NOTIFICATION_NOTICE_VALUES", "NOTICE_VALUES IS JSON");
            });

        migrationBuilder.CreateTable(
            name: "NOTIFICATION_PREFERENCE",
            columns: table => new
            {
                RECIPIENT = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                KIND = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: false),
                IN_APP = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                EMAIL = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                UPDATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_NOTIFICATION_PREFERENCE", x => new { x.RECIPIENT, x.KIND });
            });

        migrationBuilder.CreateIndex(
            name: "IX_NOTIFICATION_CREATED_AT",
            table: "NOTIFICATION",
            column: "CREATED_AT");

        migrationBuilder.CreateIndex(
            name: "IX_NOTIFICATION_RECIPIENT_CREATED_AT",
            table: "NOTIFICATION",
            columns: new[] { "RECIPIENT", "CREATED_AT" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "NOTIFICATION");

        migrationBuilder.DropTable(
            name: "NOTIFICATION_PREFERENCE");
    }
}
