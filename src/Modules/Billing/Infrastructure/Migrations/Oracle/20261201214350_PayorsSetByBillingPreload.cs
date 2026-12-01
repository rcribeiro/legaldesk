using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class PayorsSetByBillingPreload : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "PAYORS_SET_BY_BILLING_PRELOAD",
            table: "BILLING_ARRANGEMENT",
            type: "NUMBER(1)",
            nullable: false,
            defaultValue: false);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "PAYORS_SET_BY_BILLING_PRELOAD",
            table: "BILLING_ARRANGEMENT");
    }
}
