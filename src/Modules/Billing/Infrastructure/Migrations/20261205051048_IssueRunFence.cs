using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class IssueRunFence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "attempts",
                table: "issue_request_unit",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "redated_at",
                table: "issuance",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "run_attempt",
                table: "issuance",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateOnly>(
                name: "last_issue_date",
                table: "invoice_series",
                type: "date",
                nullable: true);

            // The series' high-water date starts at the latest Draft numbered in it (invoices.md §3.4.3 item ii); ISO text on Oracle sorts as dates.
            migrationBuilder.Sql("UPDATE invoice_series SET last_issue_date = (SELECT MAX(d.issue_date) FROM draft_invoice d WHERE d.series_id = invoice_series.id)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "attempts",
                table: "issue_request_unit");

            migrationBuilder.DropColumn(
                name: "redated_at",
                table: "issuance");

            migrationBuilder.DropColumn(
                name: "run_attempt",
                table: "issuance");

            migrationBuilder.DropColumn(
                name: "last_issue_date",
                table: "invoice_series");
        }
    }
}
