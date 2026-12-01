using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <summary>
    /// Invoice Contacts on the arrangement's Payors and the per-Payor overrides (ADR-0035 §7, billing-arrangements.md §1.2, plan
    /// step 4). Every existing Payor gets itself as its primary Invoice Contact; the keys to Legal's person and contact points
    /// are cross-module (ADR-0031), written as SQL after the rows.
    /// </summary>
    public partial class InvoiceContacts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "cover_letter_language_override",
                table: "billing_arrangement_payor",
                type: "character varying(5)",
                maxLength: 5,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "currency_override",
                table: "billing_arrangement_payor",
                type: "character varying(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "invoice_language_override",
                table: "billing_arrangement_payor",
                type: "character varying(5)",
                maxLength: 5,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "billing_arrangement_payor_contact",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    person_id = table.Column<Guid>(type: "uuid", nullable: false),
                    email_id = table.Column<Guid>(type: "uuid", nullable: true),
                    address_id = table.Column<Guid>(type: "uuid", nullable: true),
                    phone_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_primary = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    payor_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_billing_arrangement_payor_contact", x => x.id);
                    table.ForeignKey(
                        name: "fk_billing_arrangement_payor_contact_payor",
                        column: x => x.payor_id,
                        principalTable: "billing_arrangement_payor",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_billing_arrangement_payor_contact_address_id",
                table: "billing_arrangement_payor_contact",
                column: "address_id");

            migrationBuilder.CreateIndex(
                name: "ix_billing_arrangement_payor_contact_email_id",
                table: "billing_arrangement_payor_contact",
                column: "email_id");

            migrationBuilder.CreateIndex(
                name: "ix_billing_arrangement_payor_contact_payor_id_sort_order",
                table: "billing_arrangement_payor_contact",
                columns: new[] { "payor_id", "sort_order" });

            migrationBuilder.CreateIndex(
                name: "ix_billing_arrangement_payor_contact_person_id",
                table: "billing_arrangement_payor_contact",
                column: "person_id");

            migrationBuilder.CreateIndex(
                name: "ix_billing_arrangement_payor_contact_phone_id",
                table: "billing_arrangement_payor_contact",
                column: "phone_id");

            // Every existing Payor: itself as its primary Invoice Contact, at its main e-mail (ADR-0035 §7); contact id = Payor id.
            migrationBuilder.Sql("INSERT INTO billing_arrangement_payor_contact (id, payor_id, person_id, is_primary, sort_order) SELECT p.id, p.id, p.person_id, TRUE, 0 FROM billing_arrangement_payor p WHERE NOT EXISTS (SELECT 1 FROM billing_arrangement_payor_contact c WHERE c.payor_id = p.id)");

            // Legal's person and contact points (ADR-0031): Legal is migrated before Billing; contact points are never deleted.
            migrationBuilder.Sql("ALTER TABLE billing_arrangement_payor_contact ADD CONSTRAINT fk_billing_arrangement_payor_contact_person FOREIGN KEY (person_id) REFERENCES person (id) ON DELETE RESTRICT");
            migrationBuilder.Sql("ALTER TABLE billing_arrangement_payor_contact ADD CONSTRAINT fk_billing_arrangement_payor_contact_email FOREIGN KEY (email_id) REFERENCES person_email (id) ON DELETE RESTRICT");
            migrationBuilder.Sql("ALTER TABLE billing_arrangement_payor_contact ADD CONSTRAINT fk_billing_arrangement_payor_contact_address FOREIGN KEY (address_id) REFERENCES person_address (id) ON DELETE RESTRICT");
            migrationBuilder.Sql("ALTER TABLE billing_arrangement_payor_contact ADD CONSTRAINT fk_billing_arrangement_payor_contact_phone FOREIGN KEY (phone_id) REFERENCES person_phone (id) ON DELETE RESTRICT");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "billing_arrangement_payor_contact");

            migrationBuilder.DropColumn(
                name: "cover_letter_language_override",
                table: "billing_arrangement_payor");

            migrationBuilder.DropColumn(
                name: "currency_override",
                table: "billing_arrangement_payor");

            migrationBuilder.DropColumn(
                name: "invoice_language_override",
                table: "billing_arrangement_payor");
        }
    }
}
