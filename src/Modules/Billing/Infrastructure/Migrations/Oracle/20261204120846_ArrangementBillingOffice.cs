using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class ArrangementBillingOffice : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "BILLING_OFFICE_ID",
                table: "BILLING_ARRANGEMENT",
                type: "RAW(16)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_BILLING_ARRANGEMENT_BILLING_OFFICE_ID",
                table: "BILLING_ARRANGEMENT",
                column: "BILLING_OFFICE_ID");

            BillingOfficeSql.Up(migrationBuilder, oracle: true); // FK to Legal's office (ADR-0031), today's office on existing rows, open Pre-bills freeze it
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            BillingOfficeSql.Down(migrationBuilder);

            migrationBuilder.DropIndex(
                name: "IX_BILLING_ARRANGEMENT_BILLING_OFFICE_ID",
                table: "BILLING_ARRANGEMENT");

            migrationBuilder.DropColumn(
                name: "BILLING_OFFICE_ID",
                table: "BILLING_ARRANGEMENT");
        }
    }
}
