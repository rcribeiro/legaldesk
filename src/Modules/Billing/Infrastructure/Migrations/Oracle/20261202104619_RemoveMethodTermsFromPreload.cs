using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class RemoveMethodTermsFromPreload : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "METHOD_TERMS_FROM_PRELOAD",
            table: "BILLING_ARRANGEMENT");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "METHOD_TERMS_FROM_PRELOAD",
            table: "BILLING_ARRANGEMENT",
            type: "NUMBER(1)",
            nullable: false,
            defaultValue: false);
    }
}
