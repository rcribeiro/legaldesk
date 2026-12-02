using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class BillingStopped : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "stopped_by_user",
                table: "billing_arrangement",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "stopped_expenses_reason",
                table: "billing_arrangement",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "stopped_fees_reason",
                table: "billing_arrangement",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "stopped_from_preload",
                table: "billing_arrangement",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "stopped_services_reason",
                table: "billing_arrangement",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "stopped_success_fees_reason",
                table: "billing_arrangement",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "stopped_by_user",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "stopped_expenses_reason",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "stopped_fees_reason",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "stopped_from_preload",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "stopped_services_reason",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "stopped_success_fees_reason",
                table: "billing_arrangement");
        }
    }
}
