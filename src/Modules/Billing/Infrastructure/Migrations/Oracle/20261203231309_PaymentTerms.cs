using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class PaymentTerms : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "LAST_NUMBER_SET_BY_USER",
            table: "INVOICE_SERIES",
            type: "NUMBER(1)",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<string>(
            name: "PAYMENT_TERMS_OVERRIDE",
            table: "BILLING_ARRANGEMENT_PAYOR",
            type: "CLOB",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "PAYMENT_TERMS",
            table: "BILLING_ARRANGEMENT",
            type: "CLOB",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "PAYMENT_TERMS_SET_BY_USER",
            table: "BILLING_ARRANGEMENT",
            type: "NUMBER(1)",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateTable(
            name: "CLIENT_PAYMENT_TERMS",
            columns: table => new
            {
                CLIENT_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                TERMS = table.Column<string>(type: "CLOB", nullable: true),
                DAYS_NATIONAL = table.Column<int>(type: "NUMBER(10)", nullable: true),
                DAYS_FOREIGN = table.Column<int>(type: "NUMBER(10)", nullable: true),
                LEGACY_SOURCE = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true),
                UPDATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                UPDATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CLIENT_PAYMENT_TERMS", x => x.CLIENT_ID);
                table.CheckConstraint("CK_CLIENT_PAYMENT_TERMS_DAYS_FOREIGN", "DAYS_FOREIGN BETWEEN 0 AND 365");
                table.CheckConstraint("CK_CLIENT_PAYMENT_TERMS_DAYS_NATIONAL", "DAYS_NATIONAL BETWEEN 0 AND 365");
                table.CheckConstraint("CK_CLIENT_PAYMENT_TERMS_TERMS", "TERMS IS JSON");
            });

        migrationBuilder.AddCheckConstraint(
            name: "CK_BILLING_ARRANGEMENT_PAYOR_PAYMENT_TERMS_OVERRIDE",
            table: "BILLING_ARRANGEMENT_PAYOR",
            sql: "PAYMENT_TERMS_OVERRIDE IS JSON");

        migrationBuilder.AddCheckConstraint(
            name: "CK_BILLING_ARRANGEMENT_PAYMENT_TERMS",
            table: "BILLING_ARRANGEMENT",
            sql: "PAYMENT_TERMS IS JSON");

        // Cross-module key to Legal's client (ADR-0031).
        migrationBuilder.Sql("ALTER TABLE CLIENT_PAYMENT_TERMS ADD CONSTRAINT FK_CLIENT_PAYMENT_TERMS_CLIENT FOREIGN KEY (CLIENT_ID) REFERENCES CLIENT (ID)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "CLIENT_PAYMENT_TERMS");

        migrationBuilder.DropCheckConstraint(
            name: "CK_BILLING_ARRANGEMENT_PAYOR_PAYMENT_TERMS_OVERRIDE",
            table: "BILLING_ARRANGEMENT_PAYOR");

        migrationBuilder.DropCheckConstraint(
            name: "CK_BILLING_ARRANGEMENT_PAYMENT_TERMS",
            table: "BILLING_ARRANGEMENT");

        migrationBuilder.DropColumn(
            name: "LAST_NUMBER_SET_BY_USER",
            table: "INVOICE_SERIES");

        migrationBuilder.DropColumn(
            name: "PAYMENT_TERMS_OVERRIDE",
            table: "BILLING_ARRANGEMENT_PAYOR");

        migrationBuilder.DropColumn(
            name: "PAYMENT_TERMS",
            table: "BILLING_ARRANGEMENT");

        migrationBuilder.DropColumn(
            name: "PAYMENT_TERMS_SET_BY_USER",
            table: "BILLING_ARRANGEMENT");
    }
}
