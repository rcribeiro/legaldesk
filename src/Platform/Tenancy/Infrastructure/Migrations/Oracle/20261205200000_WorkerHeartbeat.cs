using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Tenancy.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class WorkerHeartbeat : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "WORKER_HEARTBEAT",
            schema: "PLATFORM",
            columns: table => new
            {
                WORKER_ID = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                SEEN_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WORKER_HEARTBEAT", x => x.WORKER_ID);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "WORKER_HEARTBEAT",
            schema: "PLATFORM");
    }
}
