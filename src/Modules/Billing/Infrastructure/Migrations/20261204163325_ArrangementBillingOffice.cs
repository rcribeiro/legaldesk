using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ArrangementBillingOffice : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "billing_office_id",
                table: "billing_arrangement",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_billing_arrangement_billing_office_id",
                table: "billing_arrangement",
                column: "billing_office_id");

            BillingOfficeSql.Up(migrationBuilder, oracle: false); // FK to Legal's office (ADR-0031), today's office on existing rows, open Pre-bills freeze it
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            BillingOfficeSql.Down(migrationBuilder);

            migrationBuilder.DropIndex(
                name: "ix_billing_arrangement_billing_office_id",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "billing_office_id",
                table: "billing_arrangement");
        }
    }
}
