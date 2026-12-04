using Microsoft.EntityFrameworkCore.Migrations;

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations;

/// <summary>
/// The raw parts of the <c>ArrangementBillingOffice</c> migration on both databases (docs/specs/billing-arrangements.md §1, invoices.md
/// §3.4.2). <b>Frozen:</b> never edit once released. The migration adds the column, runs <see cref="Backfill"/>, then
/// <see cref="Constraints"/>, then the index: the UPDATEs run before any index or key on the column has to be kept up row by row.
/// <list type="bullet">
/// <item>Existing arrangements made in the platform take the office their invoices would have been issued in until now (the
/// Matter-office chain the issue used): the Office of the Matter they are presented as, when it has a fees row in force this month; else
/// of the Matter of their oldest fees row in force; else of their oldest fees row at any time; else of their oldest coverage row of any
/// kind in force, then at any time. Only Matters that have an Office are considered. Arrangements the Pre-load brought (a legacy key)
/// take none here: a migrated Matter's Office is the legacy Caso's own (SISJURI <c>PASTA.ESCRITORIO</c>), not the office it was billed
/// in, so the next Pre-load run sets theirs from the legacy (<c>ORGNCODIG</c>, <c>ID_ESCRITORIO</c>) or raises its Data Issue. An
/// arrangement left without one is set <i>Incomplete</i> at once (its stored status would otherwise stay <i>Ready</i> until the month
/// turns), and can't bill until its office is set.</item>
/// <item>Pre-bills not canceled freeze an office: the one of their latest Draft Invoice when they have any (issued or <i>Em ajuste</i>:
/// a re-issue stays in the series it used), else their arrangement's, else (on an arrangement made in the platform) the Office of
/// their first section's Matter (by position) that has one, as the issue's fallback did. An open Pre-bill of an arrangement the
/// Pre-load brought, still without an office, stays without: its issue is refused <c>no-billing-office</c> until it is generated again
/// after the next Pre-load run (or a User) sets the arrangement's office.</item>
/// <item>Cross-module keys to Legal's <c>office</c> (ADR-0031) on both columns, added after the data; on PostgreSQL <c>NOT VALID</c>
/// then validated. EF runs the migration in one transaction there, so the locks are held to its commit either way: this keeps the check
/// to one pass over each table after the UPDATEs, not a shorter lock; the release's maintenance window covers it.</item>
/// </list>
/// Every UPDATE only touches rows still without an office, so a run that stopped part-way (Oracle commits DDL) runs again. Plain UPDATEs
/// with correlated subqueries over indexed keys, portable as written (ADR-0026); months compare as dates on PostgreSQL and as
/// <c>YYYY-MM-DD</c> text on Oracle, both in order.
/// </summary>
internal static class BillingOfficeSql
{
    public static void Up(MigrationBuilder migrationBuilder, bool oracle)
    {
        foreach (var statement in Backfill(oracle).Concat(Constraints(oracle)))
        {
            migrationBuilder.Sql(statement);
        }
    }

    public static void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("ALTER TABLE prebill DROP CONSTRAINT fk_prebill_office");
        migrationBuilder.Sql("ALTER TABLE billing_arrangement DROP CONSTRAINT fk_billing_arrangement_office");
    }

    /// <summary>The data steps, in order (also run by the migration's tests on both databases).</summary>
    public static IReadOnlyList<string> Backfill(bool oracle)
    {
        var month = oracle ? "TO_CHAR(TRUNC(SYSDATE, 'MM'), 'YYYY-MM-DD')" : "CAST(date_trunc('month', CURRENT_DATE) AS date)";
        string InForce(string c) => $"{c}.from_month <= {month} AND ({c}.to_month IS NULL OR {c}.to_month >= {month})";
        string Fees(string c) => $"{c}.item_kind = 'Fees'";

        // The office of the arrangement's oldest coverage row (by creation, then id) that passes the filter and whose Matter has one.
        string Oldest(Func<string, string> filter) =>
            "UPDATE billing_arrangement a SET billing_office_id = (SELECT m.office_id FROM billing_coverage c JOIN matter m ON m.id = c.matter_id " +
            $"WHERE c.arrangement_id = a.id AND m.office_id IS NOT NULL AND {filter("c")} AND NOT EXISTS (SELECT 1 FROM billing_coverage d " +
            $"JOIN matter n ON n.id = d.matter_id WHERE d.arrangement_id = a.id AND n.office_id IS NOT NULL AND {filter("d")} " +
            "AND (d.created_at < c.created_at OR (d.created_at = c.created_at AND d.id < c.id)))) " +
            "WHERE a.billing_office_id IS NULL AND a.legacy_source IS NULL AND EXISTS (SELECT 1 FROM billing_coverage e JOIN matter o ON o.id = e.matter_id " +
            $"WHERE e.arrangement_id = a.id AND o.office_id IS NOT NULL AND {filter("e")})";

        return
        [
            // 1. The Matter it is presented as, when it bills that Matter's fees this month.
            "UPDATE billing_arrangement a SET billing_office_id = (SELECT m.office_id FROM matter m WHERE m.id = a.presented_as_matter_id) " +
            "WHERE a.billing_office_id IS NULL AND a.legacy_source IS NULL AND a.presented_as_matter_id IS NOT NULL AND EXISTS (SELECT 1 FROM billing_coverage c " +
            "JOIN matter m ON m.id = c.matter_id WHERE c.arrangement_id = a.id AND c.matter_id = a.presented_as_matter_id AND m.office_id IS NOT NULL " +
            $"AND {Fees("c")} AND {InForce("c")})",

            // 2-5. Its oldest fees row in force, any fees row, any row in force, any row.
            Oldest(c => $"{Fees(c)} AND {InForce(c)}"),
            Oldest(Fees),
            Oldest(InForce),
            Oldest(_ => "1 = 1"),

            // 6. Still without one: not ready to bill, now rather than when the month turns (BillingDbContext.RefreshStatusAsync).
            "UPDATE billing_arrangement SET status = 'Incomplete' WHERE billing_office_id IS NULL AND status = 'Ready'",

            // 7. Pre-bills with Draft Invoices keep the office of their latest one (by creation, then id).
            "UPDATE prebill p SET billing_office_id = (SELECT di.office_id FROM draft_invoice di WHERE di.prebill_id = p.id AND NOT EXISTS " +
            "(SELECT 1 FROM draft_invoice dj WHERE dj.prebill_id = p.id AND (dj.created_at > di.created_at OR (dj.created_at = di.created_at AND dj.id > di.id)))) " +
            "WHERE p.billing_office_id IS NULL AND p.state <> 'Canceled' AND EXISTS (SELECT 1 FROM draft_invoice dk WHERE dk.prebill_id = p.id)",

            // 8. Else their arrangement's.
            "UPDATE prebill p SET billing_office_id = (SELECT a.billing_office_id FROM billing_arrangement a WHERE a.id = p.arrangement_id) " +
            "WHERE p.billing_office_id IS NULL AND p.state <> 'Canceled' AND EXISTS " +
            "(SELECT 1 FROM billing_arrangement b WHERE b.id = p.arrangement_id AND b.billing_office_id IS NOT NULL)",

            // 9. Else, on an arrangement made in the platform, the Office of their first section's Matter that has one. One the Pre-load
            //    brought stays without: its Matters' Offices are the legacy Casos' own (PASTA.ESCRITORIO), never the office it bills from.
            "UPDATE prebill p SET billing_office_id = (SELECT m.office_id FROM prebill_matter s JOIN matter m ON m.id = s.matter_id " +
            "WHERE s.prebill_id = p.id AND m.office_id IS NOT NULL AND NOT EXISTS (SELECT 1 FROM prebill_matter t JOIN matter n ON n.id = t.matter_id " +
            "WHERE t.prebill_id = p.id AND n.office_id IS NOT NULL AND t.position < s.position)) " +
            "WHERE p.billing_office_id IS NULL AND p.state <> 'Canceled' AND EXISTS (SELECT 1 FROM prebill_matter u JOIN matter o ON o.id = u.matter_id " +
            "WHERE u.prebill_id = p.id AND o.office_id IS NOT NULL) " +
            "AND NOT EXISTS (SELECT 1 FROM billing_arrangement l WHERE l.id = p.arrangement_id AND l.legacy_source IS NOT NULL)",
        ];
    }

    /// <summary>The cross-module keys, after the data (ADR-0031).</summary>
    public static IReadOnlyList<string> Constraints(bool oracle) => oracle
        ?
        [
            "ALTER TABLE billing_arrangement ADD CONSTRAINT fk_billing_arrangement_office FOREIGN KEY (billing_office_id) REFERENCES office (id)",
            "ALTER TABLE prebill ADD CONSTRAINT fk_prebill_office FOREIGN KEY (billing_office_id) REFERENCES office (id)",
        ]
        :
        [
            "ALTER TABLE billing_arrangement ADD CONSTRAINT fk_billing_arrangement_office FOREIGN KEY (billing_office_id) REFERENCES office (id) ON DELETE RESTRICT NOT VALID",
            "ALTER TABLE billing_arrangement VALIDATE CONSTRAINT fk_billing_arrangement_office",
            "ALTER TABLE prebill ADD CONSTRAINT fk_prebill_office FOREIGN KEY (billing_office_id) REFERENCES office (id) ON DELETE RESTRICT NOT VALID",
            "ALTER TABLE prebill VALIDATE CONSTRAINT fk_prebill_office",
        ];
}
