using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PayorBillingOffice : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "billing_office_id",
                table: "prebill_payor_total",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "billing_office_override_id",
                table: "billing_arrangement_payor",
                type: "uuid",
                nullable: true);

            PayorBillingOfficeSql.Up(migrationBuilder, oracle: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            PayorBillingOfficeSql.Down(migrationBuilder);

            migrationBuilder.DropColumn(
                name: "billing_office_id",
                table: "prebill_payor_total");

            migrationBuilder.DropColumn(
                name: "billing_office_override_id",
                table: "billing_arrangement_payor");
        }
    }
}
