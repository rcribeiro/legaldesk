using Microsoft.EntityFrameworkCore.Migrations;

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations;

/// <summary>
/// The raw parts of the <c>ArrangementBillingOffice</c> migration on both databases (docs/specs/billing-arrangements.md §1, invoices.md
/// §3.4.2). <b>Frozen:</b> never edit once released.
/// <list type="bullet">
/// <item>the cross-module key from <c>billing_arrangement.billing_office_id</c> to Legal's <c>office</c> (ADR-0031), and the Pre-bill's,
/// which froze nothing until now;</item>
/// <item>existing arrangements take the office the issue used until now: the Office of the Matter they present as, when they bill its
/// fees, else of the Matter of their oldest fees row (a Matter with no Office leaves it empty: the arrangement can't bill until a
/// User sets it, and the Pre-load sets it from the legacy billing office);</item>
/// <item>Pre-bills not issued yet freeze their arrangement's office.</item>
/// </list>
/// Plain UPDATEs with correlated subqueries, portable as written (ADR-0026); one pass over the arrangements, indexed lookups per row.
/// </summary>
internal static class BillingOfficeSql
{
    public static void Up(MigrationBuilder migrationBuilder, bool oracle)
    {
        migrationBuilder.Sql(oracle
            ? "ALTER TABLE billing_arrangement ADD CONSTRAINT fk_billing_arrangement_office FOREIGN KEY (billing_office_id) REFERENCES office (id)"
            : "ALTER TABLE billing_arrangement ADD CONSTRAINT fk_billing_arrangement_office FOREIGN KEY (billing_office_id) REFERENCES office (id) ON DELETE RESTRICT");

        // 1. The Matter it presents as, when it bills that Matter's fees.
        migrationBuilder.Sql(
            "UPDATE billing_arrangement a SET billing_office_id = (SELECT m.office_id FROM matter m WHERE m.id = a.presented_as_matter_id) " +
            "WHERE a.billing_office_id IS NULL AND a.presented_as_matter_id IS NOT NULL AND EXISTS (SELECT 1 FROM billing_coverage c " +
            "WHERE c.arrangement_id = a.id AND c.matter_id = a.presented_as_matter_id AND c.item_kind = 'Fees')");

        // 2. Else the Matter of its oldest fees row (by creation, then id).
        migrationBuilder.Sql(
            "UPDATE billing_arrangement a SET billing_office_id = (SELECT m.office_id FROM billing_coverage c JOIN matter m ON m.id = c.matter_id " +
            "WHERE c.arrangement_id = a.id AND c.item_kind = 'Fees' AND NOT EXISTS (SELECT 1 FROM billing_coverage d WHERE d.arrangement_id = a.id " +
            "AND d.item_kind = 'Fees' AND (d.created_at < c.created_at OR (d.created_at = c.created_at AND d.id < c.id)))) " +
            "WHERE a.billing_office_id IS NULL");

        // 3. Pre-bills not issued yet freeze it (an issued one keeps what its issue used).
        migrationBuilder.Sql(
            "UPDATE prebill p SET billing_office_id = (SELECT a.billing_office_id FROM billing_arrangement a WHERE a.id = p.arrangement_id) " +
            "WHERE p.billing_office_id IS NULL AND p.state NOT IN ('DraftIssued', 'Canceled')");
    }

    public static void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("ALTER TABLE billing_arrangement DROP CONSTRAINT fk_billing_arrangement_office");
}
