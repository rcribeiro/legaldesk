using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class InvoicesList : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_INVOICE_INVOICE_NUMBER_ID",
            table: "INVOICE",
            columns: new[] { "INVOICE_NUMBER", "ID" });

        migrationBuilder.CreateIndex(
            name: "IX_FIXED_FEE_INSTALMENT_BILLED_PREBILL_ID",
            table: "FIXED_FEE_INSTALMENT",
            column: "BILLED_PREBILL_ID");

        migrationBuilder.AddForeignKey(
            name: "FK_FIXED_FEE_INSTALMENT_PREBILLS_BILLED_PREBILL_ID",
            table: "FIXED_FEE_INSTALMENT",
            column: "BILLED_PREBILL_ID",
            principalTable: "PREBILL",
            principalColumn: "ID",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_FIXED_FEE_INSTALMENT_PREBILLS_BILLED_PREBILL_ID",
            table: "FIXED_FEE_INSTALMENT");

        migrationBuilder.DropIndex(
            name: "IX_INVOICE_INVOICE_NUMBER_ID",
            table: "INVOICE");

        migrationBuilder.DropIndex(
            name: "IX_FIXED_FEE_INSTALMENT_BILLED_PREBILL_ID",
            table: "FIXED_FEE_INSTALMENT");
    }
}
