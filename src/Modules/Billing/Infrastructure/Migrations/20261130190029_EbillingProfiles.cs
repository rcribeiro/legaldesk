using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class EbillingProfiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ebilling_profile",
                columns: table => new
                {
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    code_set_id = table.Column<Guid>(type: "uuid", nullable: true),
                    requires_task = table.Column<bool>(type: "boolean", nullable: false),
                    requires_activity = table.Column<bool>(type: "boolean", nullable: false),
                    requires_expense = table.Column<bool>(type: "boolean", nullable: false),
                    ledes_format = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ebilling_profile", x => x.client_id);
                    table.CheckConstraint("CK_EBILLING_PROFILE_LEDES_FORMAT", "ledes_format IN ('Ledes1998B', 'Ledes1998BIV2', 'Ledes1998BIV5', 'LedesXml20', 'LedesXml21', 'LedesXml22')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_ebilling_profile_code_set_id",
                table: "ebilling_profile",
                column: "code_set_id");

            // Legal's client and Time & Expense's ebilling_code_set (ADR-0031): both modules are migrated before Billing.
            migrationBuilder.Sql("ALTER TABLE ebilling_profile ADD CONSTRAINT fk_ebilling_profile_client FOREIGN KEY (client_id) REFERENCES client (id) ON DELETE RESTRICT");
            migrationBuilder.Sql("ALTER TABLE ebilling_profile ADD CONSTRAINT fk_ebilling_profile_code_set FOREIGN KEY (code_set_id) REFERENCES ebilling_code_set (id) ON DELETE RESTRICT");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ebilling_profile");
        }
    }
}
