using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Messaging.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class OutboxLease : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "LEASED_UNTIL",
            table: "OUTBOX_MESSAGE",
            type: "TIMESTAMP(7) WITH TIME ZONE",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "LEASED_UNTIL",
            table: "OUTBOX_MESSAGE");
    }
}
