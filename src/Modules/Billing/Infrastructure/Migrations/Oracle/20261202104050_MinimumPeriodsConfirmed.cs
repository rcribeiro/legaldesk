using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class MinimumPeriodsConfirmed : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_BILLING_ARRANGEMENT_CHANGE_KIND",
            table: "BILLING_ARRANGEMENT_CHANGE");

        migrationBuilder.AddColumn<string>(
            name: "MINIMUM_CONFIRMED_THROUGH",
            table: "BILLING_ARRANGEMENT",
            type: "NVARCHAR2(10)",
            nullable: true);

        migrationBuilder.AddCheckConstraint(
            name: "CK_BILLING_ARRANGEMENT_CHANGE_KIND",
            table: "BILLING_ARRANGEMENT_CHANGE",
            sql: "KIND IN ('Created', 'Updated', 'CoverageChanged', 'CoverageMovedIn', 'CoverageMovedOut', 'Deactivated', 'Activated', 'PayorsMerged', 'InstalmentsGenerated', 'InstalmentAdded', 'InstalmentChanged', 'InstalmentApproved', 'InstalmentUnapproved', 'InstalmentDeleted', 'MinimumPeriodsConfirmed')");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_BILLING_ARRANGEMENT_CHANGE_KIND",
            table: "BILLING_ARRANGEMENT_CHANGE");

        migrationBuilder.DropColumn(
            name: "MINIMUM_CONFIRMED_THROUGH",
            table: "BILLING_ARRANGEMENT");

        migrationBuilder.AddCheckConstraint(
            name: "CK_BILLING_ARRANGEMENT_CHANGE_KIND",
            table: "BILLING_ARRANGEMENT_CHANGE",
            sql: "KIND IN ('Created', 'Updated', 'CoverageChanged', 'CoverageMovedIn', 'CoverageMovedOut', 'Deactivated', 'Activated', 'PayorsMerged', 'InstalmentsGenerated', 'InstalmentAdded', 'InstalmentChanged', 'InstalmentApproved', 'InstalmentUnapproved', 'InstalmentDeleted')");
    }
}
