using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class BillingIssuesList : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "arrangement_id",
                table: "billing_issue",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "batch_id",
                table: "billing_issue",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "client_id",
                table: "billing_issue",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "dismiss_reason",
                table: "billing_issue",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "dismissed_through",
                table: "billing_issue",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "items_changed_at",
                table: "billing_issue",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "opened_on",
                table: "billing_issue",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            migrationBuilder.CreateTable(
                name: "billing_issue_event",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    issue_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    changed_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    items = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_billing_issue_event", x => x.id);
                    table.CheckConstraint("CK_BILLING_ISSUE_EVENT_KIND", "kind IN ('Raised', 'Resolved', 'Dismissed', 'Reopened', 'Recurred')");
                    table.ForeignKey(
                        name: "fk_billing_issue_event_billing_issue_issue_id",
                        column: x => x.issue_id,
                        principalTable: "billing_issue",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_billing_issue_arrangement_id_state",
                table: "billing_issue",
                columns: new[] { "arrangement_id", "state" });

            migrationBuilder.CreateIndex(
                name: "ix_billing_issue_batch_id",
                table: "billing_issue",
                column: "batch_id");

            migrationBuilder.CreateIndex(
                name: "ix_billing_issue_client_id_state",
                table: "billing_issue",
                columns: new[] { "client_id", "state" });

            migrationBuilder.CreateIndex(
                name: "ix_billing_issue_matter_id_opened_at_id",
                table: "billing_issue",
                columns: new[] { "matter_id", "opened_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_billing_issue_opened_at_id",
                table: "billing_issue",
                columns: new[] { "opened_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_billing_issue_opened_on",
                table: "billing_issue",
                column: "opened_on");

            migrationBuilder.CreateIndex(
                name: "ix_billing_issue_state_code",
                table: "billing_issue",
                columns: new[] { "state", "code" });

            migrationBuilder.CreateIndex(
                name: "ix_billing_issue_state_opened_at_id",
                table: "billing_issue",
                columns: new[] { "state", "opened_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_billing_issue_event_issue_id_at",
                table: "billing_issue_event",
                columns: new[] { "issue_id", "occurred_at" });

            // Existing issues' new columns and the billing-issues.* Permissions (spec §13a); see BillingIssuesListSql.
            BillingIssuesListSql.Up(migrationBuilder, oracle: false);

            migrationBuilder.AddForeignKey(
                name: "fk_billing_issue_billing_arrangement_arrangement_id",
                table: "billing_issue",
                column: "arrangement_id",
                principalTable: "billing_arrangement",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            BillingIssuesListSql.Down(migrationBuilder);

            migrationBuilder.DropForeignKey(
                name: "fk_billing_issue_billing_arrangement_arrangement_id",
                table: "billing_issue");

            migrationBuilder.DropTable(
                name: "billing_issue_event");

            migrationBuilder.DropIndex(
                name: "ix_billing_issue_arrangement_id_state",
                table: "billing_issue");

            migrationBuilder.DropIndex(
                name: "ix_billing_issue_batch_id",
                table: "billing_issue");

            migrationBuilder.DropIndex(
                name: "ix_billing_issue_client_id_state",
                table: "billing_issue");

            migrationBuilder.DropIndex(
                name: "ix_billing_issue_matter_id_opened_at_id",
                table: "billing_issue");

            migrationBuilder.DropIndex(
                name: "ix_billing_issue_opened_at_id",
                table: "billing_issue");

            migrationBuilder.DropIndex(
                name: "ix_billing_issue_opened_on",
                table: "billing_issue");

            migrationBuilder.DropIndex(
                name: "ix_billing_issue_state_code",
                table: "billing_issue");

            migrationBuilder.DropIndex(
                name: "ix_billing_issue_state_opened_at_id",
                table: "billing_issue");

            migrationBuilder.DropColumn(
                name: "arrangement_id",
                table: "billing_issue");

            migrationBuilder.DropColumn(
                name: "batch_id",
                table: "billing_issue");

            migrationBuilder.DropColumn(
                name: "client_id",
                table: "billing_issue");

            migrationBuilder.DropColumn(
                name: "dismiss_reason",
                table: "billing_issue");

            migrationBuilder.DropColumn(
                name: "dismissed_through",
                table: "billing_issue");

            migrationBuilder.DropColumn(
                name: "items_changed_at",
                table: "billing_issue");

            migrationBuilder.DropColumn(
                name: "opened_on",
                table: "billing_issue");
        }
    }
}
