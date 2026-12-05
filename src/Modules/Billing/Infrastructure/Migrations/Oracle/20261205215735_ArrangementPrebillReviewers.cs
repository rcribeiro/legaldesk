using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class ArrangementPrebillReviewers : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "BILLING_ARRANGEMENT_REVIEWER",
            columns: table => new
            {
                ARRANGEMENT_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PROFESSIONAL_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                POSITION = table.Column<int>(type: "NUMBER(10)", nullable: false),
                ADDED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                ADDED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                LEGACY_SOURCE = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: true),
                LEGACY_ID = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BILLING_ARRANGEMENT_REVIEWER", x => new { x.ARRANGEMENT_ID, x.PROFESSIONAL_ID });
                table.CheckConstraint("CK_BILLING_ARRANGEMENT_REVIEWER_POSITION", "POSITION BETWEEN 0 AND 9");
            });

        migrationBuilder.CreateIndex(
            name: "IX_BILLING_ARRANGEMENT_REVIEWER_PROFESSIONAL_ID",
            table: "BILLING_ARRANGEMENT_REVIEWER",
            column: "PROFESSIONAL_ID");

        // ADR-0051: the arrangement within Billing; the Professional across modules (Time & Expense, registered earlier).
        migrationBuilder.Sql("ALTER TABLE BILLING_ARRANGEMENT_REVIEWER ADD CONSTRAINT FK_BILLING_ARR_REVIEWER_ARRANGEMENT FOREIGN KEY (ARRANGEMENT_ID) REFERENCES BILLING_ARRANGEMENT (ID) ON DELETE CASCADE");
        migrationBuilder.Sql("ALTER TABLE BILLING_ARRANGEMENT_REVIEWER ADD CONSTRAINT FK_BILLING_ARR_REVIEWER_PROFESSIONAL FOREIGN KEY (PROFESSIONAL_ID) REFERENCES PROFESSIONAL (ID)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "BILLING_ARRANGEMENT_REVIEWER");
    }
}
