using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle
{
    /// <summary>
    /// Invoice Contacts on the arrangement's Payors and the per-Payor overrides (ADR-0035 §7, billing-arrangements.md §1.2, plan
    /// step 4). Every existing Payor gets itself as its primary Invoice Contact (contact id = Payor id, so it runs again safely);
    /// the keys to Legal's person and contact points are cross-module (ADR-0031), written as SQL after the rows.
    /// </summary>
    public partial class InvoiceContacts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
        migrationBuilder.AddColumn<string>(
            name: "COVER_LETTER_LANGUAGE_OVERRIDE",
            table: "BILLING_ARRANGEMENT_PAYOR",
            type: "NVARCHAR2(5)",
            maxLength: 5,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "CURRENCY_OVERRIDE",
            table: "BILLING_ARRANGEMENT_PAYOR",
            type: "NVARCHAR2(3)",
            maxLength: 3,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "INVOICE_LANGUAGE_OVERRIDE",
            table: "BILLING_ARRANGEMENT_PAYOR",
            type: "NVARCHAR2(5)",
            maxLength: 5,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "BILLING_ARRANGEMENT_PAYOR_CONTACT",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PERSON_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                EMAIL_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                ADDRESS_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                PHONE_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                IS_PRIMARY = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                SORT_ORDER = table.Column<int>(type: "NUMBER(10)", nullable: false),
                PAYOR_ID = table.Column<Guid>(type: "RAW(16)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BILLING_ARRANGEMENT_PAYOR_CONTACT", x => x.ID);
                table.ForeignKey(
                    name: "FK_BILLING_ARRANGEMENT_PAYOR_CONTACT_PAYOR",
                    column: x => x.PAYOR_ID,
                    principalTable: "BILLING_ARRANGEMENT_PAYOR",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_BILLING_ARRANGEMENT_PAYOR_CONTACT_ADDRESS_ID",
            table: "BILLING_ARRANGEMENT_PAYOR_CONTACT",
            column: "ADDRESS_ID");

        migrationBuilder.CreateIndex(
            name: "IX_BILLING_ARRANGEMENT_PAYOR_CONTACT_EMAIL_ID",
            table: "BILLING_ARRANGEMENT_PAYOR_CONTACT",
            column: "EMAIL_ID");

        migrationBuilder.CreateIndex(
            name: "IX_BILLING_ARRANGEMENT_PAYOR_CONTACT_PERSON_ID",
            table: "BILLING_ARRANGEMENT_PAYOR_CONTACT",
            column: "PERSON_ID");

        migrationBuilder.CreateIndex(
            name: "IX_BILLING_ARRANGEMENT_PAYOR_CONTACT_PHONE_ID",
            table: "BILLING_ARRANGEMENT_PAYOR_CONTACT",
            column: "PHONE_ID");

        migrationBuilder.CreateIndex(
            name: "IX_BILLING_ARRANGEMENT_PAYOR_CONTACT_PAYOR_ID_SORT_ORDER",
            table: "BILLING_ARRANGEMENT_PAYOR_CONTACT",
            columns: new[] { "PAYOR_ID", "SORT_ORDER" });

        // Every existing Payor: itself as its primary Invoice Contact, at its main e-mail (ADR-0035 §7).
        migrationBuilder.Sql("INSERT INTO BILLING_ARRANGEMENT_PAYOR_CONTACT (ID, PAYOR_ID, PERSON_ID, IS_PRIMARY, SORT_ORDER) SELECT p.ID, p.ID, p.PERSON_ID, 1, 0 FROM BILLING_ARRANGEMENT_PAYOR p WHERE NOT EXISTS (SELECT 1 FROM BILLING_ARRANGEMENT_PAYOR_CONTACT c WHERE c.PAYOR_ID = p.ID)");

        // Legal's person and contact points (ADR-0031): Legal is migrated before Billing; contact points are never deleted.
        migrationBuilder.Sql("ALTER TABLE BILLING_ARRANGEMENT_PAYOR_CONTACT ADD CONSTRAINT FK_BILLING_ARRANGEMENT_PAYOR_CONTACT_PERSON FOREIGN KEY (PERSON_ID) REFERENCES PERSON (ID)");
        migrationBuilder.Sql("ALTER TABLE BILLING_ARRANGEMENT_PAYOR_CONTACT ADD CONSTRAINT FK_BILLING_ARRANGEMENT_PAYOR_CONTACT_EMAIL FOREIGN KEY (EMAIL_ID) REFERENCES PERSON_EMAIL (ID)");
        migrationBuilder.Sql("ALTER TABLE BILLING_ARRANGEMENT_PAYOR_CONTACT ADD CONSTRAINT FK_BILLING_ARRANGEMENT_PAYOR_CONTACT_ADDRESS FOREIGN KEY (ADDRESS_ID) REFERENCES PERSON_ADDRESS (ID)");
        migrationBuilder.Sql("ALTER TABLE BILLING_ARRANGEMENT_PAYOR_CONTACT ADD CONSTRAINT FK_BILLING_ARRANGEMENT_PAYOR_CONTACT_PHONE FOREIGN KEY (PHONE_ID) REFERENCES PERSON_PHONE (ID)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "BILLING_ARRANGEMENT_PAYOR_CONTACT");
            migrationBuilder.DropColumn(name: "COVER_LETTER_LANGUAGE_OVERRIDE", table: "BILLING_ARRANGEMENT_PAYOR");
            migrationBuilder.DropColumn(name: "CURRENCY_OVERRIDE", table: "BILLING_ARRANGEMENT_PAYOR");
            migrationBuilder.DropColumn(name: "INVOICE_LANGUAGE_OVERRIDE", table: "BILLING_ARRANGEMENT_PAYOR");
        }
    }
}
