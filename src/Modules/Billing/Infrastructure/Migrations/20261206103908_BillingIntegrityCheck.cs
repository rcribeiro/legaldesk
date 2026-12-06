using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class BillingIntegrityCheck : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "integrity_check_run",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    window_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    @checked = table.Column<int>(name: "checked", type: "integer", nullable: false),
                    found = table.Column<int>(type: "integer", nullable: false),
                    resolved = table.Column<int>(type: "integer", nullable: false),
                    skipped = table.Column<int>(type: "integer", nullable: false),
                    dropped = table.Column<int>(type: "integer", nullable: false),
                    carry = table.Column<string>(type: "jsonb", nullable: false),
                    marks = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_integrity_check_run", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "integrity_finding",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    check_code = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    subject_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    subject_id = table.Column<Guid>(type: "uuid", nullable: false),
                    detail = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    first_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    occurrences = table.Column<int>(type: "integer", nullable: false),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_integrity_finding", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_issuance_ended_at",
                table: "issuance",
                column: "ended_at");

            migrationBuilder.CreateIndex(
                name: "ix_invoice_canceled_at",
                table: "invoice",
                column: "canceled_at");

            migrationBuilder.CreateIndex(
                name: "ix_integrity_check_run_started_at",
                table: "integrity_check_run",
                column: "started_at");

            migrationBuilder.CreateIndex(
                name: "ix_integrity_finding_check_code_subject_id_resolved_at",
                table: "integrity_finding",
                columns: new[] { "check_code", "subject_id", "resolved_at" });

            migrationBuilder.CreateIndex(
                name: "ix_integrity_finding_resolved_at_last_seen_at_id",
                table: "integrity_finding",
                columns: new[] { "resolved_at", "last_seen_at", "id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "integrity_check_run");

            migrationBuilder.DropTable(
                name: "integrity_finding");

            migrationBuilder.DropIndex(
                name: "ix_issuance_ended_at",
                table: "issuance");

            migrationBuilder.DropIndex(
                name: "ix_invoice_canceled_at",
                table: "invoice");
        }
    }
}
