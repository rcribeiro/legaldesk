using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class BillingIntegrityCheck : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "INTEGRITY_CHECK_RUN",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                STARTED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                ENDED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                WINDOW_FROM = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                CHECKED = table.Column<int>(type: "NUMBER(10)", nullable: false),
                FOUND = table.Column<int>(type: "NUMBER(10)", nullable: false),
                RESOLVED = table.Column<int>(type: "NUMBER(10)", nullable: false),
                SKIPPED = table.Column<int>(type: "NUMBER(10)", nullable: false),
                DROPPED = table.Column<int>(type: "NUMBER(10)", nullable: false),
                CARRY = table.Column<string>(type: "CLOB", nullable: false),
                MARKS = table.Column<string>(type: "CLOB", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_INTEGRITY_CHECK_RUN", x => x.ID);
                table.CheckConstraint("CK_INTEGRITY_CHECK_RUN_CARRY", "CARRY IS JSON");
                table.CheckConstraint("CK_INTEGRITY_CHECK_RUN_MARKS", "MARKS IS JSON");
            });

        migrationBuilder.CreateTable(
            name: "INTEGRITY_FINDING",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                CHECK_CODE = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: false),
                SUBJECT_KIND = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                SUBJECT_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                DETAIL = table.Column<string>(type: "NCLOB", maxLength: 4000, nullable: false),
                FIRST_SEEN_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                LAST_SEEN_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                OCCURRENCES = table.Column<int>(type: "NUMBER(10)", nullable: false),
                RESOLVED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_INTEGRITY_FINDING", x => x.ID);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ISSUANCE_ENDED_AT",
            table: "ISSUANCE",
            column: "ENDED_AT");

        migrationBuilder.CreateIndex(
            name: "IX_INVOICE_CANCELED_AT",
            table: "INVOICE",
            column: "CANCELED_AT");

        migrationBuilder.CreateIndex(
            name: "IX_INTEGRITY_CHECK_RUN_STARTED_AT",
            table: "INTEGRITY_CHECK_RUN",
            column: "STARTED_AT");

        migrationBuilder.CreateIndex(
            name: "IX_INTEGRITY_FINDING_CHECK_CODE_SUBJECT_ID_RESOLVED_AT",
            table: "INTEGRITY_FINDING",
            columns: new[] { "CHECK_CODE", "SUBJECT_ID", "RESOLVED_AT" });

        migrationBuilder.CreateIndex(
            name: "IX_INTEGRITY_FINDING_RESOLVED_AT_LAST_SEEN_AT_ID",
            table: "INTEGRITY_FINDING",
            columns: new[] { "RESOLVED_AT", "LAST_SEEN_AT", "ID" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "INTEGRITY_CHECK_RUN");

        migrationBuilder.DropTable(
            name: "INTEGRITY_FINDING");

        migrationBuilder.DropIndex(
            name: "IX_ISSUANCE_ENDED_AT",
            table: "ISSUANCE");

        migrationBuilder.DropIndex(
            name: "IX_INVOICE_CANCELED_AT",
            table: "INVOICE");
    }
}
