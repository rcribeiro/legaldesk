using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class InvoiceDocuments : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_INVOICE_EVENT_KIND",
            table: "INVOICE_EVENT");

        migrationBuilder.AddColumn<string>(
            name: "ISSUER",
            table: "INVOICE",
            type: "CLOB",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ISSUER",
            table: "DRAFT_INVOICE",
            type: "CLOB",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "INVOICE_DOCUMENT",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                OWNER_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                OWNER_KIND = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                ORIGIN = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                PART = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                LANGUAGE = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: false),
                VOLUME = table.Column<int>(type: "NUMBER(10)", nullable: false),
                DOCUMENT_VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false),
                YEAR = table.Column<int>(type: "NUMBER(10)", nullable: false),
                SECTIONS = table.Column<string>(type: "CLOB", nullable: true),
                PRINT_MODEL_VERSION = table.Column<int>(type: "NUMBER(10)", nullable: true),
                RENDERER = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: true),
                FILE_KEY = table.Column<string>(type: "NVARCHAR2(400)", maxLength: 400, nullable: true),
                ATTEMPT = table.Column<int>(type: "NUMBER(10)", nullable: true),
                SIZE_BYTES = table.Column<long>(type: "NUMBER(19)", nullable: true),
                SHA256 = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: true),
                STATE = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                ERROR_CODE = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true),
                REQUESTED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CREATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                GENERATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_INVOICE_DOCUMENT", x => x.ID);
                table.CheckConstraint("CK_INVOICE_DOCUMENT_DOCUMENT_VERSION", "DOCUMENT_VERSION BETWEEN 0 AND 9999");
                table.CheckConstraint("CK_INVOICE_DOCUMENT_ORIGIN", "ORIGIN IN ('Platform', 'Legacy')");
                table.CheckConstraint("CK_INVOICE_DOCUMENT_OWNER_KIND", "OWNER_KIND IN ('Invoice', 'Draft')");
                table.CheckConstraint("CK_INVOICE_DOCUMENT_PART", "PART IN ('Letter', 'Report', 'Combined', 'TimeDetail')");
                table.CheckConstraint("CK_INVOICE_DOCUMENT_SECTIONS", "SECTIONS IS JSON");
                table.CheckConstraint("CK_INVOICE_DOCUMENT_STATE", "STATE IN ('Queued', 'Ready', 'Failed')");
                table.CheckConstraint("CK_INVOICE_DOCUMENT_VOLUME", "VOLUME BETWEEN 1 AND 9999");
            });

        migrationBuilder.CreateTable(
            name: "INVOICE_DOCUMENT_DOWNLOAD",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                DOCUMENT_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                VIA = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                TOKEN_HASH = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: true),
                TOKEN_EXPIRES_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                REDEEMED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_INVOICE_DOCUMENT_DOWNLOAD", x => x.ID);
                table.CheckConstraint("CK_INVOICE_DOCUMENT_DOWNLOAD_VIA", "VIA IN ('SignedLink', 'ApiStream')");
                table.ForeignKey(
                    name: "FK_INVOICE_DOCUMENT_DOWNLOAD_INVOICE_DOCUMENT_DOCUMENT_ID",
                    column: x => x.DOCUMENT_ID,
                    principalTable: "INVOICE_DOCUMENT",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.AddCheckConstraint(
            name: "CK_INVOICE_EVENT_KIND",
            table: "INVOICE_EVENT",
            sql: "KIND IN ('Issued', 'Approved', 'ApprovalUndone', 'Canceled', 'Invoiced', 'ApprovalSkipped', 'DocumentGenerated', 'DocumentFailed', 'DocumentRequested')");

        migrationBuilder.AddCheckConstraint(
            name: "CK_INVOICE_ISSUER",
            table: "INVOICE",
            sql: "ISSUER IS JSON");

        migrationBuilder.AddCheckConstraint(
            name: "CK_DRAFT_INVOICE_ISSUER",
            table: "DRAFT_INVOICE",
            sql: "ISSUER IS JSON");

        migrationBuilder.CreateIndex(
            name: "IX_INVOICE_DOCUMENT_OWNER_ID_PART_LANGUAGE_VOLUME_DOCUMENT_VERSION",
            table: "INVOICE_DOCUMENT",
            columns: new[] { "OWNER_ID", "PART", "LANGUAGE", "VOLUME", "DOCUMENT_VERSION" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_INVOICE_DOCUMENT_DOWNLOAD_DOCUMENT_ID_AT",
            table: "INVOICE_DOCUMENT_DOWNLOAD",
            columns: new[] { "DOCUMENT_ID", "AT" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "INVOICE_DOCUMENT_DOWNLOAD");

        migrationBuilder.DropTable(
            name: "INVOICE_DOCUMENT");

        migrationBuilder.DropCheckConstraint(
            name: "CK_INVOICE_EVENT_KIND",
            table: "INVOICE_EVENT");

        migrationBuilder.DropCheckConstraint(
            name: "CK_INVOICE_ISSUER",
            table: "INVOICE");

        migrationBuilder.DropCheckConstraint(
            name: "CK_DRAFT_INVOICE_ISSUER",
            table: "DRAFT_INVOICE");

        migrationBuilder.DropColumn(
            name: "ISSUER",
            table: "INVOICE");

        migrationBuilder.DropColumn(
            name: "ISSUER",
            table: "DRAFT_INVOICE");

        migrationBuilder.AddCheckConstraint(
            name: "CK_INVOICE_EVENT_KIND",
            table: "INVOICE_EVENT",
            sql: "KIND IN ('Issued', 'Approved', 'ApprovalUndone', 'Canceled', 'Invoiced', 'ApprovalSkipped')");
    }
}
