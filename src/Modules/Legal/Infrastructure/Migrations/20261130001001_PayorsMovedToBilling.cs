using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PayorsMovedToBilling : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // matter_payor left Legal's model: Payors live on the Billing Arrangement (ADR-0045 §4). Billing's BillingArrangements
            // migration, which runs after Legal's (ADR-0031), copies its rows into one arrangement per Matter and drops it.
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Billing's migration recreates matter_payor when it is rolled back.
        }
    }
}
