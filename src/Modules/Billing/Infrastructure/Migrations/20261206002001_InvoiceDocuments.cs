using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InvoiceDocuments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_INVOICE_EVENT_KIND",
                table: "invoice_event");

            migrationBuilder.AddColumn<string>(
                name: "issuer",
                table: "invoice",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "issuer",
                table: "draft_invoice",
                type: "jsonb",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "invoice_document",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    origin = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    part = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    language = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    volume = table.Column<int>(type: "integer", nullable: false),
                    document_version = table.Column<int>(type: "integer", nullable: false),
                    year = table.Column<int>(type: "integer", nullable: false),
                    sections = table.Column<string>(type: "jsonb", nullable: true),
                    print_model_version = table.Column<int>(type: "integer", nullable: true),
                    renderer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    file_key = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    attempt = table.Column<int>(type: "integer", nullable: true),
                    size_bytes = table.Column<long>(type: "bigint", nullable: true),
                    sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    error_code = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    requested_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    generated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_invoice_document", x => x.id);
                    table.CheckConstraint("CK_INVOICE_DOCUMENT_DOCUMENT_VERSION", "document_version BETWEEN 0 AND 9999");
                    table.CheckConstraint("CK_INVOICE_DOCUMENT_ORIGIN", "origin IN ('Platform', 'Legacy')");
                    table.CheckConstraint("CK_INVOICE_DOCUMENT_OWNER_KIND", "owner_kind IN ('Invoice', 'Draft')");
                    table.CheckConstraint("CK_INVOICE_DOCUMENT_PART", "part IN ('Letter', 'Report', 'Combined', 'TimeDetail')");
                    table.CheckConstraint("CK_INVOICE_DOCUMENT_STATE", "state IN ('Queued', 'Ready', 'Failed')");
                    table.CheckConstraint("CK_INVOICE_DOCUMENT_VOLUME", "volume BETWEEN 1 AND 9999");
                });

            migrationBuilder.CreateTable(
                name: "invoice_document_download",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    document_id = table.Column<Guid>(type: "uuid", nullable: false),
                    by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    via = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    token_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    redeemed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_invoice_document_download", x => x.id);
                    table.CheckConstraint("CK_INVOICE_DOCUMENT_DOWNLOAD_VIA", "via IN ('SignedLink', 'ApiStream')");
                    table.ForeignKey(
                        name: "fk_invoice_document_download_invoice_document_document_id",
                        column: x => x.document_id,
                        principalTable: "invoice_document",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_INVOICE_EVENT_KIND",
                table: "invoice_event",
                sql: "kind IN ('Issued', 'Approved', 'ApprovalUndone', 'Canceled', 'Invoiced', 'ApprovalSkipped', 'DocumentGenerated', 'DocumentFailed', 'DocumentRequested')");

            migrationBuilder.CreateIndex(
                name: "ix_invoice_document_owner_id_part_language_volume_document_ver",
                table: "invoice_document",
                columns: new[] { "owner_id", "part", "language", "volume", "document_version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_invoice_document_download_document_id_at",
                table: "invoice_document_download",
                columns: new[] { "document_id", "at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "invoice_document_download");

            migrationBuilder.DropTable(
                name: "invoice_document");

            migrationBuilder.DropCheckConstraint(
                name: "CK_INVOICE_EVENT_KIND",
                table: "invoice_event");

            migrationBuilder.DropColumn(
                name: "issuer",
                table: "invoice");

            migrationBuilder.DropColumn(
                name: "issuer",
                table: "draft_invoice");

            migrationBuilder.AddCheckConstraint(
                name: "CK_INVOICE_EVENT_KIND",
                table: "invoice_event",
                sql: "kind IN ('Issued', 'Approved', 'ApprovalUndone', 'Canceled', 'Invoiced', 'ApprovalSkipped')");
        }
    }
}
