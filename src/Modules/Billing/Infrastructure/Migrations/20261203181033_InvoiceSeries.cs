using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InvoiceSeries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "invoice_series",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    office_id = table.Column<Guid>(type: "uuid", nullable: false),
                    document = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    first_number = table.Column<long>(type: "bigint", nullable: false),
                    next_number = table.Column<long>(type: "bigint", nullable: false),
                    last_number = table.Column<long>(type: "bigint", nullable: true),
                    highest_issued = table.Column<long>(type: "bigint", nullable: true),
                    prefix = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    legacy_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_invoice_series", x => x.id);
                    table.CheckConstraint("CK_INVOICE_SERIES_DOCUMENT", "document IN ('Invoice', 'Draft')");
                    table.CheckConstraint("CK_INVOICE_SERIES_FIRST_NUMBER", "first_number BETWEEN 1 AND 9999999999");
                    table.CheckConstraint("CK_INVOICE_SERIES_KIND", "kind IN ('Standard', 'ForeignCurrency', 'ExpensesOnly', 'FeesOnly')");
                    table.CheckConstraint("CK_INVOICE_SERIES_NEXT_NUMBER", "next_number BETWEEN 1 AND 10000000000");
                });

            migrationBuilder.CreateTable(
                name: "invoice_series_change",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    series_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    changed_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    action = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    detail = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_invoice_series_change", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "invoice_series_reserved",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    series_id = table.Column<Guid>(type: "uuid", nullable: false),
                    range_from = table.Column<long>(type: "bigint", nullable: false),
                    range_to = table.Column<long>(type: "bigint", nullable: false),
                    reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    legacy_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_invoice_series_reserved", x => x.id);
                    table.CheckConstraint("CK_INVOICE_SERIES_RESERVED_RANGE", "range_from <= range_to");
                    table.ForeignKey(
                        name: "fk_invoice_series_reserved_invoice_series_series_id",
                        column: x => x.series_id,
                        principalTable: "invoice_series",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_invoice_series_legacy_key",
                table: "invoice_series",
                column: "legacy_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_invoice_series_office_id_document_kind",
                table: "invoice_series",
                columns: new[] { "office_id", "document", "kind" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_invoice_series_change_series_id_occurred_at",
                table: "invoice_series_change",
                columns: new[] { "series_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "ix_invoice_series_reserved_series_id_range_from",
                table: "invoice_series_reserved",
                columns: new[] { "series_id", "range_from" });
            InvoiceSeriesSql.Up(migrationBuilder, oracle: false); // FKs to Legal's office and the series (ADR-0031), the built-in grant (invoices.md §3.13)
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            InvoiceSeriesSql.Down(migrationBuilder, oracle: false);

            migrationBuilder.DropTable(
                name: "invoice_series_change");

            migrationBuilder.DropTable(
                name: "invoice_series_reserved");

            migrationBuilder.DropTable(
                name: "invoice_series");
        }
    }
}
