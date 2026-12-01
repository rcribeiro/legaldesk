using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ClientInstalmentLeadDays : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "client_instalment_lead_days",
                columns: table => new
                {
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    lead_days = table.Column<int>(type: "integer", nullable: true),
                    lead_days_foreign = table.Column<int>(type: "integer", nullable: true),
                    legacy_source = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    updated_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_client_instalment_lead_days", x => x.client_id);
                    table.CheckConstraint("CK_CLIENT_INSTALMENT_LEAD_DAYS_LEAD_DAYS", "lead_days BETWEEN 0 AND 365");
                    table.CheckConstraint("CK_CLIENT_INSTALMENT_LEAD_DAYS_LEAD_DAYS_FOREIGN", "lead_days_foreign BETWEEN 0 AND 365");
                });

            // Cross-module key to Legal's client (ADR-0031).
            migrationBuilder.Sql("ALTER TABLE client_instalment_lead_days ADD CONSTRAINT fk_client_instalment_lead_days_client FOREIGN KEY (client_id) REFERENCES client (id) ON DELETE RESTRICT");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "client_instalment_lead_days");
        }
    }
}
