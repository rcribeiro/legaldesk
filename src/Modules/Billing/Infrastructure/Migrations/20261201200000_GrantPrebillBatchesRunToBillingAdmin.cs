using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class GrantPrebillBatchesRunToBillingAdmin : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder) => PrebillBatchesRunGrantSql.Up(migrationBuilder, oracle: false);

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) => PrebillBatchesRunGrantSql.Down(migrationBuilder, oracle: false);
    }
}
