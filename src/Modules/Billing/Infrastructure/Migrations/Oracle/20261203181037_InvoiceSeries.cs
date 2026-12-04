using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class InvoiceSeries : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "INVOICE_SERIES",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                OFFICE_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                DOCUMENT = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                KIND = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                FIRST_NUMBER = table.Column<long>(type: "NUMBER(19)", nullable: false),
                NEXT_NUMBER = table.Column<long>(type: "NUMBER(19)", nullable: false),
                LAST_NUMBER = table.Column<long>(type: "NUMBER(19)", nullable: true),
                HIGHEST_ISSUED = table.Column<long>(type: "NUMBER(19)", nullable: true),
                PREFIX = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: true),
                ACTIVE = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                LEGACY_KEY = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                CREATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CREATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                UPDATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                UPDATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_INVOICE_SERIES", x => x.ID);
                table.CheckConstraint("CK_INVOICE_SERIES_DOCUMENT", "DOCUMENT IN ('Invoice', 'Draft')");
                table.CheckConstraint("CK_INVOICE_SERIES_FIRST_NUMBER", "FIRST_NUMBER BETWEEN 1 AND 9999999999");
                table.CheckConstraint("CK_INVOICE_SERIES_KIND", "KIND IN ('Standard', 'ForeignCurrency', 'ExpensesOnly', 'FeesOnly')");
                table.CheckConstraint("CK_INVOICE_SERIES_NEXT_NUMBER", "NEXT_NUMBER BETWEEN 1 AND 10000000000");
            });

        migrationBuilder.CreateTable(
            name: "INVOICE_SERIES_CHANGE",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                SERIES_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                OCCURRED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                CHANGED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                ACTION = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                DETAIL = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_INVOICE_SERIES_CHANGE", x => x.ID);
            });

        migrationBuilder.CreateTable(
            name: "INVOICE_SERIES_RESERVED",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                SERIES_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                RANGE_FROM = table.Column<long>(type: "NUMBER(19)", nullable: false),
                RANGE_TO = table.Column<long>(type: "NUMBER(19)", nullable: false),
                REASON = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                LEGACY_KEY = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                CREATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CREATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_INVOICE_SERIES_RESERVED", x => x.ID);
                table.CheckConstraint("CK_INVOICE_SERIES_RESERVED_RANGE", "RANGE_FROM <= RANGE_TO");
                table.ForeignKey(
                    name: "FK_INVOICE_SERIES_RESERVED_INVOICE_SERIES_SERIES_ID",
                    column: x => x.SERIES_ID,
                    principalTable: "INVOICE_SERIES",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_INVOICE_SERIES_LEGACY_KEY",
            table: "INVOICE_SERIES",
            column: "LEGACY_KEY",
            unique: true,
            filter: "\"LEGACY_KEY\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_INVOICE_SERIES_OFFICE_ID_DOCUMENT_KIND",
            table: "INVOICE_SERIES",
            columns: new[] { "OFFICE_ID", "DOCUMENT", "KIND" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_INVOICE_SERIES_CHANGE_SERIES_ID_OCCURRED_AT",
            table: "INVOICE_SERIES_CHANGE",
            columns: new[] { "SERIES_ID", "OCCURRED_AT" });

        migrationBuilder.CreateIndex(
            name: "IX_INVOICE_SERIES_RESERVED_SERIES_ID_RANGE_FROM",
            table: "INVOICE_SERIES_RESERVED",
            columns: new[] { "SERIES_ID", "RANGE_FROM" });
        InvoiceSeriesSql.Up(migrationBuilder, oracle: true); // FKs to Legal's office and the series (ADR-0031), the built-in grant (invoices.md §3.13)
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        InvoiceSeriesSql.Down(migrationBuilder, oracle: true);

        migrationBuilder.DropTable(
            name: "INVOICE_SERIES_CHANGE");

        migrationBuilder.DropTable(
            name: "INVOICE_SERIES_RESERVED");

        migrationBuilder.DropTable(
            name: "INVOICE_SERIES");
    }
}
