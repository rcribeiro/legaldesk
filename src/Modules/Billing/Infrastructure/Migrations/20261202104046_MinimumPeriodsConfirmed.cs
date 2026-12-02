using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class MinimumPeriodsConfirmed : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_BILLING_ARRANGEMENT_CHANGE_KIND",
                table: "billing_arrangement_change");

            migrationBuilder.AddColumn<DateOnly>(
                name: "minimum_confirmed_through",
                table: "billing_arrangement",
                type: "date",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_BILLING_ARRANGEMENT_CHANGE_KIND",
                table: "billing_arrangement_change",
                sql: "kind IN ('Created', 'Updated', 'CoverageChanged', 'CoverageMovedIn', 'CoverageMovedOut', 'Deactivated', 'Activated', 'PayorsMerged', 'InstalmentsGenerated', 'InstalmentAdded', 'InstalmentChanged', 'InstalmentApproved', 'InstalmentUnapproved', 'InstalmentDeleted', 'MinimumPeriodsConfirmed')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_BILLING_ARRANGEMENT_CHANGE_KIND",
                table: "billing_arrangement_change");

            migrationBuilder.DropColumn(
                name: "minimum_confirmed_through",
                table: "billing_arrangement");

            migrationBuilder.AddCheckConstraint(
                name: "CK_BILLING_ARRANGEMENT_CHANGE_KIND",
                table: "billing_arrangement_change",
                sql: "kind IN ('Created', 'Updated', 'CoverageChanged', 'CoverageMovedIn', 'CoverageMovedOut', 'Deactivated', 'Activated', 'PayorsMerged', 'InstalmentsGenerated', 'InstalmentAdded', 'InstalmentChanged', 'InstalmentApproved', 'InstalmentUnapproved', 'InstalmentDeleted')");
        }
    }
}
