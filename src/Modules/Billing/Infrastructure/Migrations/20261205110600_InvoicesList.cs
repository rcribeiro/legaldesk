using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InvoicesList : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_invoice_invoice_number_id",
                table: "invoice",
                columns: new[] { "invoice_number", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_fixed_fee_instalment_billed_prebill_id",
                table: "fixed_fee_instalment",
                column: "billed_prebill_id");

            migrationBuilder.AddForeignKey(
                name: "fk_fixed_fee_instalment_prebills_billed_prebill_id",
                table: "fixed_fee_instalment",
                column: "billed_prebill_id",
                principalTable: "prebill",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_fixed_fee_instalment_prebills_billed_prebill_id",
                table: "fixed_fee_instalment");

            migrationBuilder.DropIndex(
                name: "ix_invoice_invoice_number_id",
                table: "invoice");

            migrationBuilder.DropIndex(
                name: "ix_fixed_fee_instalment_billed_prebill_id",
                table: "fixed_fee_instalment");
        }
    }
}
