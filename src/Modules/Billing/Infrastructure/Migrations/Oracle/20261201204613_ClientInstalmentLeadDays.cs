using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class ClientInstalmentLeadDays : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CLIENT_INSTALMENT_LEAD_DAYS",
            columns: table => new
            {
                CLIENT_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                LEAD_DAYS = table.Column<int>(type: "NUMBER(10)", nullable: true),
                LEAD_DAYS_FOREIGN = table.Column<int>(type: "NUMBER(10)", nullable: true),
                LEGACY_SOURCE = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true),
                UPDATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                UPDATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CLIENT_INSTALMENT_LEAD_DAYS", x => x.CLIENT_ID);
                table.CheckConstraint("CK_CLIENT_INSTALMENT_LEAD_DAYS_LEAD_DAYS", "LEAD_DAYS BETWEEN 0 AND 365");
                table.CheckConstraint("CK_CLIENT_INSTALMENT_LEAD_DAYS_LEAD_DAYS_FOREIGN", "LEAD_DAYS_FOREIGN BETWEEN 0 AND 365");
            });

        // Cross-module key to Legal's client (ADR-0031).
        migrationBuilder.Sql("ALTER TABLE CLIENT_INSTALMENT_LEAD_DAYS ADD CONSTRAINT FK_CLIENT_INSTALMENT_LEAD_DAYS_CLIENT FOREIGN KEY (CLIENT_ID) REFERENCES CLIENT (ID)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "CLIENT_INSTALMENT_LEAD_DAYS");
    }
}
