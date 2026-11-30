using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class UnbilledTimeIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_time_entry_billing_status_billable_on_pre_bill_matter_id_mi",
                table: "time_entry",
                columns: new[] { "billing_status", "billable", "on_pre_bill", "matter_id", "duration_minutes" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_time_entry_billing_status_billable_on_pre_bill_matter_id_mi",
                table: "time_entry");
        }
    }
}
