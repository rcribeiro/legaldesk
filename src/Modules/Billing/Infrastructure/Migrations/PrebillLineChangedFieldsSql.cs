using Microsoft.EntityFrameworkCore.Migrations;

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations;

/// <summary>
/// The <c>PrebillLineChangedFields</c> migration's data, on both databases (docs/specs/prebill-review-ux-v2.md §8, §11 "Edits").
/// <b>Frozen:</b> never edit once released. A line was "edited" once touched; from now on it is edited when it differs from its originals.
/// Every line marked edited is compared again, by comparison only (ADR-0003: no trigger, nothing left in the database):
/// <list type="bullet">
/// <item>its stored originals (Billable Time, billable, billed-as, day, Activity Type) with its Time Entry as it is now (an entry on a
/// Pre-bill changes only through it), each difference a bit of <c>changed_fields</c>;</item>
/// <item>the Narrative and the Productive Time, whose originals the lines didn't keep: their bits are set when the entry's history has a
/// Pre-bill change of them (conservative: a text typed back by hand stays marked until <i>Voltar ao original</i>);</item>
/// <item><c>edited</c> again from the bits (a line only marked reviewed, or typed back by hand, is no longer edited), then each
/// section's <c>edited_lines</c>.</item>
/// </list>
/// Batched by line id, 10,000 edited lines an UPDATE, so each statement's work and memory are bounded whatever the Pre-bills' size;
/// the whole migration is still one transaction, so the rows it changed stay locked until it commits (it runs before the Tenant is
/// served). The new columns are added with a constant default, which is metadata only on PostgreSQL 11+ and Oracle 12c+. Only edited
/// lines are read and written: a full read of <c>prebill_line</c> by its primary key, once.
/// </summary>
internal static class PrebillLineChangedFieldsSql
{
    private const int Batch = 10_000;

    public static void Up(MigrationBuilder migrationBuilder, bool oracle)
    {
        foreach (var sql in Statements(oracle))
        {
            migrationBuilder.Sql(sql);
        }
    }

    /// <summary>The statements, in order (also run by the tests on lines made to look as they were before this migration).</summary>
    public static IReadOnlyList<string> Statements(bool oracle)
    {
        if (oracle)
        {
            return [
                "DECLARE last_id RAW(16) := HEXTORAW('00000000000000000000000000000000'); upto RAW(16); " +
                "BEGIN LOOP " +
                $"SELECT MAX(ID) INTO upto FROM (SELECT ID FROM PREBILL_LINE WHERE EDITED = 1 AND ID > last_id ORDER BY ID FETCH FIRST {Batch} ROWS ONLY); " +
                "EXIT WHEN upto IS NULL; " +
                "MERGE INTO PREBILL_LINE l USING (SELECT l2.ID, " +
                "DECODE(COALESCE(te.BILLABLE_MINUTES, te.DURATION_MINUTES), COALESCE(l2.ORIGINAL_MINUTES, te.DURATION_MINUTES), 0, 1) + DECODE(te.BILLABLE, l2.ORIGINAL_BILLABLE, 0, 4) " +
                "+ DECODE(te.BILLED_AS_PROFESSIONAL_ID, l2.ORIGINAL_BILLED_AS_ID, 0, 8) + DECODE(te.WORKED_ON, l2.ORIGINAL_DAY, 0, 16) " +
                "+ CASE WHEN l2.ORIGINAL_ACTIVITY_TYPE_ID IS NOT NULL AND te.ACTIVITY_TYPE_ID <> l2.ORIGINAL_ACTIVITY_TYPE_ID THEN 32 ELSE 0 END " +
                "+ CASE WHEN EXISTS (SELECT 1 FROM TIME_ENTRY_APPROVAL_HISTORY h WHERE h.TIME_ENTRY_ID = l2.SOURCE_ID AND h.KIND = 'Prebill' " +
                "AND DBMS_LOB.INSTR(h.CHANGES, '\"narrative\"') > 0) THEN 64 ELSE 0 END " +
                "+ CASE WHEN EXISTS (SELECT 1 FROM TIME_ENTRY_APPROVAL_HISTORY h WHERE h.TIME_ENTRY_ID = l2.SOURCE_ID AND h.KIND = 'Prebill' " +
                "AND DBMS_LOB.INSTR(h.CHANGES, '\"productiveMinutes\"') > 0) THEN 2 ELSE 0 END CF " +
                "FROM PREBILL_LINE l2 JOIN TIME_ENTRY te ON te.ID = l2.SOURCE_ID WHERE l2.EDITED = 1 AND l2.ID > last_id AND l2.ID <= upto) r " +
                "ON (l.ID = r.ID) WHEN MATCHED THEN UPDATE SET l.CHANGED_FIELDS = r.CF, l.EDITED = CASE WHEN r.CF = 0 THEN 0 ELSE 1 END; " +
                "last_id := upto; END LOOP; END;",
                "MERGE INTO PREBILL_MATTER pm USING (SELECT PREBILL_ID, MATTER_POSITION, COUNT(*) N FROM PREBILL_LINE WHERE EDITED = 1 " +
                "GROUP BY PREBILL_ID, MATTER_POSITION) c ON (pm.PREBILL_ID = c.PREBILL_ID AND pm.POSITION = c.MATTER_POSITION) " +
                "WHEN MATCHED THEN UPDATE SET pm.EDITED_LINES = c.N",
            ];
        }

        return [
            "DO $$ DECLARE last_id uuid := '00000000-0000-0000-0000-000000000000'; upto uuid; " +
            "BEGIN LOOP " +
            $"SELECT b.id INTO upto FROM (SELECT id FROM prebill_line WHERE edited AND id > last_id ORDER BY id LIMIT {Batch}) b ORDER BY b.id DESC LIMIT 1; " +
            "EXIT WHEN upto IS NULL; " +
            "UPDATE prebill_line l SET changed_fields = x.b, edited = x.b <> 0 FROM (SELECT l2.id, " +
            "(CASE WHEN COALESCE(te.billable_minutes, te.duration_minutes) <> COALESCE(l2.original_minutes, te.duration_minutes) THEN 1 ELSE 0 END) " +
            "+ (CASE WHEN te.billable IS DISTINCT FROM l2.original_billable THEN 4 ELSE 0 END) " +
            "+ (CASE WHEN te.billed_as_professional_id IS DISTINCT FROM l2.original_billed_as_id THEN 8 ELSE 0 END) " +
            "+ (CASE WHEN te.worked_on IS DISTINCT FROM l2.original_day THEN 16 ELSE 0 END) " +
            "+ (CASE WHEN l2.original_activity_type_id IS NOT NULL AND te.activity_type_id <> l2.original_activity_type_id THEN 32 ELSE 0 END) " +
            "+ (CASE WHEN EXISTS (SELECT 1 FROM time_entry_approval_history h WHERE h.time_entry_id = l2.source_id AND h.kind = 'Prebill' " +
            "AND h.changes::text LIKE '%\"narrative\"%') THEN 64 ELSE 0 END) " +
            "+ (CASE WHEN EXISTS (SELECT 1 FROM time_entry_approval_history h WHERE h.time_entry_id = l2.source_id AND h.kind = 'Prebill' " +
            "AND h.changes::text LIKE '%\"productiveMinutes\"%') THEN 2 ELSE 0 END) AS b " +
            "FROM prebill_line l2 JOIN time_entry te ON te.id = l2.source_id WHERE l2.edited AND l2.id > last_id AND l2.id <= upto) x WHERE l.id = x.id; " +
            "last_id := upto; END LOOP; END $$;",
            "UPDATE prebill_matter pm SET edited_lines = c.n FROM (SELECT prebill_id, matter_position, COUNT(*) AS n FROM prebill_line WHERE edited " +
            "GROUP BY prebill_id, matter_position) c WHERE pm.prebill_id = c.prebill_id AND pm.position = c.matter_position",
        ];
    }
}
