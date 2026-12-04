using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PrebillLineWorkedMinutes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "worked_minutes",
                table: "prebill_line",
                type: "integer",
                nullable: true);

            // Lines already on a Pre-bill take their entry's Worked Time (frozen data step).
            PrebillLineWorkedMinutesSql.Up(migrationBuilder, oracle: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "worked_minutes",
                table: "prebill_line");
        }
    }
}
