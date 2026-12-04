using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PaymentTerms : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "last_number_set_by_user",
                table: "invoice_series",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "payment_terms_override",
                table: "billing_arrangement_payor",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "payment_terms",
                table: "billing_arrangement",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "payment_terms_set_by_user",
                table: "billing_arrangement",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "client_payment_terms",
                columns: table => new
                {
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terms = table.Column<string>(type: "jsonb", nullable: true),
                    days_national = table.Column<int>(type: "integer", nullable: true),
                    days_foreign = table.Column<int>(type: "integer", nullable: true),
                    legacy_source = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    updated_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_client_payment_terms", x => x.client_id);
                    table.CheckConstraint("CK_CLIENT_PAYMENT_TERMS_DAYS_FOREIGN", "days_foreign BETWEEN 0 AND 365");
                    table.CheckConstraint("CK_CLIENT_PAYMENT_TERMS_DAYS_NATIONAL", "days_national BETWEEN 0 AND 365");
                });

            // Cross-module key to Legal's client (ADR-0031).
            migrationBuilder.Sql("ALTER TABLE client_payment_terms ADD CONSTRAINT fk_client_payment_terms_client FOREIGN KEY (client_id) REFERENCES client (id) ON DELETE RESTRICT");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "client_payment_terms");

            migrationBuilder.DropColumn(
                name: "last_number_set_by_user",
                table: "invoice_series");

            migrationBuilder.DropColumn(
                name: "payment_terms_override",
                table: "billing_arrangement_payor");

            migrationBuilder.DropColumn(
                name: "payment_terms",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "payment_terms_set_by_user",
                table: "billing_arrangement");
        }
    }
}
