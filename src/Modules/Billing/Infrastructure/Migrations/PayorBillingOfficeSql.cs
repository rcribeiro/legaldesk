using Microsoft.EntityFrameworkCore.Migrations;

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations;

/// <summary>
/// The raw parts of the <c>PayorBillingOffice</c> migration on both databases (docs/specs/invoices.md §3.3, billing-arrangements.md §1.2).
/// <b>Frozen:</b> never edit once released. Cross-module keys to Legal's <c>office</c> (ADR-0031) on the Payor's own billing office and on
/// the office frozen per Payor on a Pre-bill. Both columns are new and empty, so the keys check nothing at creation. No backfill: a
/// Pre-bill's Payor row without an office means the Pre-bill's office (<c>IssueTerms.OfficeOf</c>), which never changes after generation.
/// </summary>
internal static class PayorBillingOfficeSql
{
    public static void Up(MigrationBuilder migrationBuilder, bool oracle)
    {
        var restrict = oracle ? "" : " ON DELETE RESTRICT";
        migrationBuilder.Sql(
            $"ALTER TABLE billing_arrangement_payor ADD CONSTRAINT fk_billing_arrangement_payor_office FOREIGN KEY (billing_office_override_id) REFERENCES office (id){restrict}");
        migrationBuilder.Sql($"ALTER TABLE prebill_payor_total ADD CONSTRAINT fk_prebill_payor_total_office FOREIGN KEY (billing_office_id) REFERENCES office (id){restrict}");
    }

    public static void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("ALTER TABLE prebill_payor_total DROP CONSTRAINT fk_prebill_payor_total_office");
        migrationBuilder.Sql("ALTER TABLE billing_arrangement_payor DROP CONSTRAINT fk_billing_arrangement_payor_office");
    }
}
