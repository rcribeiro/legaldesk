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

            // The data first, then the keys and the index: no index or key on the new column is maintained row by row while the
            // backfill writes every arrangement (docs/specs/billing-arrangements.md §12a).
            BillingOfficeSql.Up(migrationBuilder, oracle: false);

            migrationBuilder.CreateIndex(
                name: "ix_billing_arrangement_billing_office_id",
                table: "billing_arrangement",
                column: "billing_office_id");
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
