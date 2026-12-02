using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class BillingStopped : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "STOPPED_BY_USER",
            table: "BILLING_ARRANGEMENT",
            type: "NUMBER(1)",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<string>(
            name: "STOPPED_EXPENSES_REASON",
            table: "BILLING_ARRANGEMENT",
            type: "NVARCHAR2(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "STOPPED_FEES_REASON",
            table: "BILLING_ARRANGEMENT",
            type: "NVARCHAR2(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "STOPPED_FROM_PRELOAD",
            table: "BILLING_ARRANGEMENT",
            type: "NUMBER(1)",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<string>(
            name: "STOPPED_SERVICES_REASON",
            table: "BILLING_ARRANGEMENT",
            type: "NVARCHAR2(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "STOPPED_SUCCESS_FEES_REASON",
            table: "BILLING_ARRANGEMENT",
            type: "NVARCHAR2(200)",
            maxLength: 200,
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "STOPPED_BY_USER",
            table: "BILLING_ARRANGEMENT");

        migrationBuilder.DropColumn(
            name: "STOPPED_EXPENSES_REASON",
            table: "BILLING_ARRANGEMENT");

        migrationBuilder.DropColumn(
            name: "STOPPED_FEES_REASON",
            table: "BILLING_ARRANGEMENT");

        migrationBuilder.DropColumn(
            name: "STOPPED_FROM_PRELOAD",
            table: "BILLING_ARRANGEMENT");

        migrationBuilder.DropColumn(
            name: "STOPPED_SERVICES_REASON",
            table: "BILLING_ARRANGEMENT");

        migrationBuilder.DropColumn(
            name: "STOPPED_SUCCESS_FEES_REASON",
            table: "BILLING_ARRANGEMENT");
    }
}
