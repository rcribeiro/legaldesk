using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Messaging.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class Outbox : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "OUTBOX_MESSAGE",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                KIND = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: false),
                SCOPE_JSON = table.Column<string>(type: "NCLOB", maxLength: 4000, nullable: false),
                CREATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                PROCESSED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                ATTEMPTS = table.Column<int>(type: "NUMBER(10)", nullable: false),
                NEXT_ATTEMPT_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                ERROR = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: true),
                CURSOR = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_OUTBOX_MESSAGE", x => x.ID);
            });

        migrationBuilder.CreateIndex(
            name: "IX_OUTBOX_MESSAGE_PROCESSED_AT_NEXT_ATTEMPT_AT_CREATED_AT",
            table: "OUTBOX_MESSAGE",
            columns: new[] { "PROCESSED_AT", "NEXT_ATTEMPT_AT", "CREATED_AT" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "OUTBOX_MESSAGE");
    }
}
