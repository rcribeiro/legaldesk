using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations;

/// <summary>
/// The <c>PayorsToArrangements</c> migration's SQL, on both databases (ADR-0045 §4 and *Consequences*: one arrangement per
/// existing Matter, covering all kinds, with its Payors). <b>Frozen:</b> never edit once released. The tables come from the
/// <c>BillingArrangements</c> migration before it, so this one only moves data and adds cross-module keys.
/// <list type="number">
/// <item><b>Re-runnable after any partial failure.</b> Oracle commits each DDL statement, so a run that failed part-way is
/// retried from the first statement: every insert is guarded by NOT EXISTS, every read of <c>matter_payor</c> runs only while
/// the table exists, the keys ignore "already exists", and the table is dropped by the <b>very last</b> statement.</item>
/// <item><b>Data first.</b> One arrangement per Matter, with the Matter's id and legacy key (the Pre-load finds it again), its status computed for the month it runs in,
/// named "number – title" (its key from the Matter's own normalised title), code in creation order, the seeded hourly Fee Type
/// if still active, BRL and Portuguese; coverage of all four kinds from the opening month;
/// the Matter's Payors with their ids, addresses and shares, <b>as they are</b>: a Person paying a Matter twice stays twice,
/// with a Data Issue naming the Matter and both rows (owner decision 2026-11-30: migration never merges). Payors count as
/// set by a User (so a later Pre-load never replaces them) unless the Matter had exactly one Payor at 100% and was last
/// changed by the migration itself.</item>
/// <item><b>Then the keys</b> across modules (ADR-0031), after the rows. On PostgreSQL the whole migration is one transaction,
/// so NOT VALID followed by VALIDATE doesn't shorten the locks here; it keeps the scan in VALIDATE, which only needs a
/// share-update lock, and lets an operator run the two steps apart on a very large Tenant (spec §12a). On Oracle ENABLE
/// NOVALIDATE then VALIDATE does the same. A Payor's address is checked to be its own Person's by the application, because
/// Legal's Person merge moves addresses before Billing moves the Payors.</item>
/// <item>The <c>billing-arrangements.edit</c> Permission for the built-in Administrador de faturamento and Faturista
/// (ADR-0036 §10; owner decision 2026-11-30), then <c>matter_payor</c> dropped.</item>
/// </list>
/// </summary>
internal static class PayorsToArrangementsSql
{
    public const string EditPermission = "billing-arrangements.edit";

    /// <summary>The Data Issue of a Matter that a Person paid twice in the legacy data (both rows kept).</summary>
    public const string DuplicatePayorIssue = "payor-duplicate";

    private static readonly (string Table, string Name, string Column, string Target)[] ForeignKeys =
    [
        ("billing_arrangement", "fk_billing_arrangement_client", "client_id", "client"),
        ("billing_coverage", "fk_billing_coverage_matter", "matter_id", "matter"),
        ("billing_issue", "fk_billing_issue_matter", "matter_id", "matter"),
        ("billing_arrangement_payor", "fk_billing_arrangement_payor_person", "person_id", "person"),
        ("billing_arrangement_payor", "fk_billing_arrangement_payor_address", "address_id", "person_address"),
    ];

    public static void Up(MigrationBuilder migrationBuilder, bool oracle)
    {
        foreach (var statement in UpStatements(oracle))
        {
            migrationBuilder.Sql(statement);
        }
    }

    /// <summary>The statements of <see cref="Up"/>, in order (tests run a prefix of them to simulate a failed run).</summary>
    public static IReadOnlyList<string> UpStatements(bool oracle)
    {
        var list = new List<string>();
        var sql = (string pg, string ora) => list.Add(oracle ? ora : pg);
        var hourly = oracle ? $"HEXTORAW('{Convert.ToHexString(FeeTypesSeed.Hourly.ToByteArray())}')" : $"'{FeeTypesSeed.Hourly}'";

        // 1. One arrangement per Matter, keyed by the Matter's id, with its legacy key.
        sql(WhilePayorTableExists($"""
            INSERT INTO billing_arrangement (id, code, name, name_key, name_search, client_id, fee_type_id, currency, invoice_language, active,
              status, status_month, payors_changed_by_user, legacy_source, legacy_id, created_by, created_at, updated_by, updated_at, version)
            SELECT x.id, CAST(x.n + (SELECT COUNT(*) FROM billing_arrangement) AS varchar(20)), x.name, x.name_key,
              LEFT({ListText.SearchKeySql("x.name", oracle: false)}, 200), x.client_id,
              (SELECT t.id FROM fee_type t WHERE t.id = {hourly} AND t.active), 'BRL', 'pt-BR', TRUE,
              'Incomplete', DATE '0001-01-01', x.edited, x.legacy_source, x.legacy_id, 'migration', CURRENT_TIMESTAMP, 'migration', CURRENT_TIMESTAMP, 0
            FROM (SELECT m.id, m.client_id, m.legacy_source, m.legacy_id, LEFT(m.matter_number || ' – ' || m.title, 200) AS name,
                    LEFT(LOWER(m.matter_number) || ' – ' || m.normalized_title, 200) AS name_key,
                    NOT (m.updated_by = 'migration'
                         AND (SELECT COUNT(*) FROM matter_payor p WHERE p.matter_id = m.id) = 1
                         AND (SELECT MAX(p.share_percent) FROM matter_payor p WHERE p.matter_id = m.id) = 100) AS edited,
                    ROW_NUMBER() OVER (ORDER BY m.created_at, m.id) AS n
                  FROM matter m WHERE NOT EXISTS (SELECT 1 FROM billing_arrangement a WHERE a.id = m.id)) x
            """, oracle: false),
            WhilePayorTableExists($"""
            INSERT INTO BILLING_ARRANGEMENT (ID, CODE, NAME, NAME_KEY, NAME_SEARCH, CLIENT_ID, FEE_TYPE_ID, CURRENCY, INVOICE_LANGUAGE, ACTIVE,
              STATUS, STATUS_MONTH, PAYORS_CHANGED_BY_USER, LEGACY_SOURCE, LEGACY_ID, CREATED_BY, CREATED_AT, UPDATED_BY, UPDATED_AT, VERSION)
            SELECT x.ID, TO_CHAR(x.N + (SELECT COUNT(*) FROM BILLING_ARRANGEMENT)), x.NAME, x.NAME_KEY,
              SUBSTR({ListText.SearchKeySql("x.NAME", oracle: true)}, 1, 200), x.CLIENT_ID,
              (SELECT t.ID FROM FEE_TYPE t WHERE t.ID = {hourly} AND t.ACTIVE = 1), 'BRL', 'pt-BR', 1,
              'Incomplete', '0001-01-01', x.EDITED, x.LEGACY_SOURCE, x.LEGACY_ID, 'migration', SYSTIMESTAMP, 'migration', SYSTIMESTAMP, 0
            FROM (SELECT m.ID, m.CLIENT_ID, m.LEGACY_SOURCE, m.LEGACY_ID, SUBSTR(m.MATTER_NUMBER || N' – ' || m.TITLE, 1, 200) AS NAME,
                    SUBSTR(LOWER(m.MATTER_NUMBER) || N' – ' || m.NORMALIZED_TITLE, 1, 200) AS NAME_KEY,
                    CASE WHEN m.UPDATED_BY = 'migration'
                           AND (SELECT COUNT(*) FROM MATTER_PAYOR p WHERE p.MATTER_ID = m.ID) = 1
                           AND (SELECT MAX(p.SHARE_PERCENT) FROM MATTER_PAYOR p WHERE p.MATTER_ID = m.ID) = 100 THEN 0 ELSE 1 END AS EDITED,
                    ROW_NUMBER() OVER (ORDER BY m.CREATED_AT, m.ID) AS N
                  FROM MATTER m WHERE NOT EXISTS (SELECT 1 FROM BILLING_ARRANGEMENT a WHERE a.ID = m.ID)) x
            """, oracle: true));
        list.Add("DELETE FROM billing_counter WHERE counter_key = 'arrangement'");
        list.Add("INSERT INTO billing_counter (counter_key, counter_value) SELECT 'arrangement', COUNT(*) FROM billing_arrangement HAVING COUNT(*) > 0");

        // 2. Its coverage: every kind, from the Matter's opening month (a date on PostgreSQL, yyyy-MM-dd text on Oracle).
        sql("""
            INSERT INTO billing_coverage (id, arrangement_id, matter_id, item_kind, from_month, to_month, created_by, created_at)
            SELECT gen_random_uuid(), m.id, m.id, k.kind, CAST(date_trunc('month', m.opened_on) AS date), NULL, 'migration', CURRENT_TIMESTAMP
            FROM matter m
            CROSS JOIN (SELECT 'Fees' AS kind UNION ALL SELECT 'Services' UNION ALL SELECT 'Expenses' UNION ALL SELECT 'SuccessFees') k
            WHERE EXISTS (SELECT 1 FROM billing_arrangement a WHERE a.id = m.id)
              AND NOT EXISTS (SELECT 1 FROM billing_coverage c WHERE c.matter_id = m.id AND c.item_kind = k.kind)
            """,
            """
            INSERT INTO BILLING_COVERAGE (ID, ARRANGEMENT_ID, MATTER_ID, ITEM_KIND, FROM_MONTH, TO_MONTH, CREATED_BY, CREATED_AT)
            SELECT SYS_GUID(), m.ID, m.ID, k.KIND, SUBSTR(m.OPENED_ON, 1, 7) || '-01', NULL, 'migration', SYSTIMESTAMP
            FROM MATTER m
            CROSS JOIN (SELECT 'Fees' AS KIND FROM DUAL UNION ALL SELECT 'Services' FROM DUAL UNION ALL SELECT 'Expenses' FROM DUAL
                        UNION ALL SELECT 'SuccessFees' FROM DUAL) k
            WHERE EXISTS (SELECT 1 FROM BILLING_ARRANGEMENT a WHERE a.ID = m.ID)
              AND NOT EXISTS (SELECT 1 FROM BILLING_COVERAGE c WHERE c.MATTER_ID = m.ID AND c.ITEM_KIND = k.KIND)
            """);

        // 3. The Matter's Payors, every row as it is.
        list.Add(WhilePayorTableExists("""
            INSERT INTO billing_arrangement_payor (id, arrangement_id, person_id, address_id, share_percent)
            SELECT p.id, p.matter_id, p.person_id, p.address_id, p.share_percent FROM matter_payor p
            WHERE EXISTS (SELECT 1 FROM billing_arrangement a WHERE a.id = p.matter_id)
              AND NOT EXISTS (SELECT 1 FROM billing_arrangement_payor x WHERE x.id = p.id)
            """, oracle));

        // 4. A Person paying a Matter twice: a Data Issue on the Matter naming the rows, for the Tenant's admin to fix.
        sql(WhilePayorTableExists($"""
            INSERT INTO data_issue (id, entity, record_id, code, status, origin, legacy_id, legacy_value, raised_at, raised_on)
            SELECT gen_random_uuid(), 'matter', d.matter_id, '{DuplicatePayorIssue}', 'Open', 'migration', NULL, LEFT(d.rows_text, 2000), CURRENT_TIMESTAMP, (CURRENT_TIMESTAMP AT TIME ZONE 'America/Sao_Paulo')::date
            FROM (SELECT p.matter_id, string_agg(CAST(p.id AS text), ', ' ORDER BY p.id) AS rows_text FROM matter_payor p
                  WHERE EXISTS (SELECT 1 FROM matter_payor q WHERE q.matter_id = p.matter_id AND q.person_id = p.person_id AND q.id <> p.id)
                  GROUP BY p.matter_id) d
            WHERE NOT EXISTS (SELECT 1 FROM data_issue i WHERE i.entity = 'matter' AND i.record_id = d.matter_id AND i.code = '{DuplicatePayorIssue}')
            """, oracle: false),
            WhilePayorTableExists($"""
            INSERT INTO DATA_ISSUE (ID, ENTITY, RECORD_ID, CODE, STATUS, ORIGIN, LEGACY_ID, LEGACY_VALUE, RAISED_AT, RAISED_ON)
            SELECT SYS_GUID(), 'matter', d.MATTER_ID, '{DuplicatePayorIssue}', 'Open', 'migration', NULL, SUBSTR(d.ROWS_TEXT, 1, 2000), SYSTIMESTAMP, TO_CHAR(SYSTIMESTAMP AT TIME ZONE 'America/Sao_Paulo', 'YYYY-MM-DD')
            FROM (SELECT p.MATTER_ID, LISTAGG(RAWTOHEX(p.ID), ', ') WITHIN GROUP (ORDER BY p.ID) AS ROWS_TEXT FROM MATTER_PAYOR p
                  WHERE EXISTS (SELECT 1 FROM MATTER_PAYOR q WHERE q.MATTER_ID = p.MATTER_ID AND q.PERSON_ID = p.PERSON_ID AND q.ID <> p.ID)
                  GROUP BY p.MATTER_ID) d
            WHERE NOT EXISTS (SELECT 1 FROM DATA_ISSUE i WHERE i.ENTITY = 'matter' AND i.RECORD_ID = d.MATTER_ID AND i.CODE = '{DuplicatePayorIssue}')
            """, oracle: true));
        list.Add(RecountMatterIssues(oracle));

        // 5. History.
        sql("""
            INSERT INTO billing_arrangement_change (id, arrangement_id, kind, reason, changed_by, changed_at)
            SELECT gen_random_uuid(), a.id, 'Created', 'Payors moved from the Matter (ADR-0045)', 'migration', CURRENT_TIMESTAMP FROM billing_arrangement a
            WHERE NOT EXISTS (SELECT 1 FROM billing_arrangement_change c WHERE c.arrangement_id = a.id)
            """,
            """
            INSERT INTO BILLING_ARRANGEMENT_CHANGE (ID, ARRANGEMENT_ID, KIND, REASON, CHANGED_BY, CHANGED_AT)
            SELECT SYS_GUID(), a.ID, 'Created', 'Payors moved from the Matter (ADR-0045)', 'migration', SYSTIMESTAMP FROM BILLING_ARRANGEMENT a
            WHERE NOT EXISTS (SELECT 1 FROM BILLING_ARRANGEMENT_CHANGE c WHERE c.ARRANGEMENT_ID = a.ID)
            """);

        // 5b. Each new arrangement's status for this month, as the application computes it (BillingDbContext.RefreshStatusAsync):
        // ready when it has a Fee Type that needs no terms the platform doesn't store yet, shares adding up to 100.00 and
        // coverage in force; the nightly Coverage Check keeps it current when the month turns.
        sql("""
            UPDATE billing_arrangement a SET status_month = CAST(date_trunc('month', CURRENT_DATE) AS date),
              status = CASE WHEN a.active AND a.fee_type_id IS NOT NULL
                AND EXISTS (SELECT 1 FROM fee_type t WHERE t.id = a.fee_type_id AND t.method IN ('Hourly', 'NoCharge'))
                AND (SELECT SUM(p.share_percent) FROM billing_arrangement_payor p WHERE p.arrangement_id = a.id) = 100
                AND EXISTS (SELECT 1 FROM billing_coverage c WHERE c.arrangement_id = a.id
                  AND c.from_month <= CAST(date_trunc('month', CURRENT_DATE) AS date)
                  AND (c.to_month IS NULL OR c.to_month >= CAST(date_trunc('month', CURRENT_DATE) AS date)))
                THEN 'Ready' WHEN a.active THEN 'Incomplete' ELSE 'Inactive' END
            WHERE a.status_month = DATE '0001-01-01'
            """,
            """
            UPDATE BILLING_ARRANGEMENT a SET STATUS_MONTH = TO_CHAR(SYSDATE, 'YYYY-MM') || '-01',
              STATUS = CASE WHEN a.ACTIVE = 1 AND a.FEE_TYPE_ID IS NOT NULL
                AND EXISTS (SELECT 1 FROM FEE_TYPE t WHERE t.ID = a.FEE_TYPE_ID AND t.METHOD IN ('Hourly', 'NoCharge'))
                AND (SELECT SUM(p.SHARE_PERCENT) FROM BILLING_ARRANGEMENT_PAYOR p WHERE p.ARRANGEMENT_ID = a.ID) = 100
                AND EXISTS (SELECT 1 FROM BILLING_COVERAGE c WHERE c.ARRANGEMENT_ID = a.ID
                  AND c.FROM_MONTH <= TO_CHAR(SYSDATE, 'YYYY-MM') || '-01'
                  AND (c.TO_MONTH IS NULL OR c.TO_MONTH >= TO_CHAR(SYSDATE, 'YYYY-MM') || '-01'))
                THEN 'Ready' WHEN a.ACTIVE = 1 THEN 'Incomplete' ELSE 'Inactive' END
            WHERE a.STATUS_MONTH = '0001-01-01'
            """);

        // 6. The keys across modules, after the rows (see the class summary on locks).
        foreach (var (table, name, column, target) in ForeignKeys)
        {
            if (oracle)
            {
                list.Add(Guarded($"ALTER TABLE {table.ToUpperInvariant()} ADD CONSTRAINT {name.ToUpperInvariant()} FOREIGN KEY ({column.ToUpperInvariant()}) " +
                    $"REFERENCES {target.ToUpperInvariant()} (ID) ENABLE NOVALIDATE", -2275, -2264));
                list.Add($"ALTER TABLE {table.ToUpperInvariant()} MODIFY CONSTRAINT {name.ToUpperInvariant()} VALIDATE");
            }
            else
            {
                list.Add($"ALTER TABLE {table} DROP CONSTRAINT IF EXISTS {name}");
                list.Add($"ALTER TABLE {table} ADD CONSTRAINT {name} FOREIGN KEY ({column}) REFERENCES {target} (id) ON DELETE RESTRICT NOT VALID");
                list.Add($"ALTER TABLE {table} VALIDATE CONSTRAINT {name}");
            }
        }

        // 7. Permissions, then the old table, last.
        foreach (var profile in new[] { "billing-admin", "billing-clerk" })
        {
            list.Add($"INSERT INTO profile_permission (profile_id, permission) SELECT id, '{EditPermission}' FROM profile WHERE built_in_key = '{profile}' " +
                $"AND NOT EXISTS (SELECT 1 FROM profile_permission pp WHERE pp.profile_id = profile.id AND pp.permission = '{EditPermission}')");
        }

        sql("DROP TABLE IF EXISTS matter_payor", Guarded("DROP TABLE MATTER_PAYOR CASCADE CONSTRAINTS", -942));
        return list;
    }

    /// <summary>
    /// Back to Payors on the Matter, with nothing lost: every Matter gets the Payors of its own arrangement (the one with its id,
    /// else the one that bills its fees from the latest month), with their ids when that arrangement bills only this Matter.
    /// <c>matter_payor</c> comes back as Legal's migrations left it (keys, check, deferred Person-address key, indexes), so
    /// Legal's older Down migrations still find what they drop. Then the arrangements' data is removed (the table drops follow).
    /// Every step can run again.
    /// </summary>
    public static void Down(MigrationBuilder migrationBuilder, bool oracle)
    {
        var sql = (string pg, string ora) => migrationBuilder.Sql(oracle ? ora : pg);
        migrationBuilder.Sql($"DELETE FROM profile_permission WHERE permission = '{EditPermission}'");
        foreach (var (table, name, _, _) in ForeignKeys)
        {
            sql($"ALTER TABLE {table} DROP CONSTRAINT IF EXISTS {name}", Guarded($"ALTER TABLE {table.ToUpperInvariant()} DROP CONSTRAINT {name.ToUpperInvariant()}", -2443));
        }

        sql("""
            CREATE TABLE IF NOT EXISTS matter_payor (id uuid NOT NULL, matter_id uuid NOT NULL, person_id uuid NOT NULL, address_id uuid,
              share_percent numeric(5,2) NOT NULL,
              CONSTRAINT pk_matter_payor PRIMARY KEY (id),
              CONSTRAINT fk_matter_payor_matter_matter_id FOREIGN KEY (matter_id) REFERENCES matter (id) ON DELETE CASCADE,
              CONSTRAINT fk_matter_payor_person_person_id FOREIGN KEY (person_id) REFERENCES person (id) ON DELETE RESTRICT,
              CONSTRAINT "CK_MATTER_PAYOR_SHARE_PERCENT" CHECK (share_percent BETWEEN 0.01 AND 100))
            """,
            Guarded("""
            CREATE TABLE MATTER_PAYOR (ID RAW(16) NOT NULL, MATTER_ID RAW(16) NOT NULL, PERSON_ID RAW(16) NOT NULL, ADDRESS_ID RAW(16),
              SHARE_PERCENT DECIMAL(5,2) NOT NULL,
              CONSTRAINT PK_MATTER_PAYOR PRIMARY KEY (ID),
              CONSTRAINT FK_MATTER_PAYOR_MATTER_MATTER_ID FOREIGN KEY (MATTER_ID) REFERENCES MATTER (ID) ON DELETE CASCADE,
              CONSTRAINT FK_MATTER_PAYOR_PERSON_PERSON_ID FOREIGN KEY (PERSON_ID) REFERENCES PERSON (ID),
              CONSTRAINT CK_MATTER_PAYOR_SHARE_PERCENT CHECK (SHARE_PERCENT BETWEEN 0.01 AND 100))
            """, -955));
        sql("""
            INSERT INTO matter_payor (id, matter_id, person_id, address_id, share_percent)
            SELECT CASE WHEN (SELECT COUNT(DISTINCT c2.matter_id) FROM billing_coverage c2 WHERE c2.arrangement_id = p.arrangement_id) <= 1
                     THEN p.id ELSE gen_random_uuid() END,
                   m.id, p.person_id, p.address_id, p.share_percent
            FROM matter m JOIN billing_arrangement_payor p ON p.arrangement_id = COALESCE(
              (SELECT a.id FROM billing_arrangement a WHERE a.id = m.id),
              (SELECT c.arrangement_id FROM billing_coverage c WHERE c.matter_id = m.id AND c.item_kind = 'Fees' ORDER BY c.from_month DESC, c.id LIMIT 1))
            WHERE NOT EXISTS (SELECT 1 FROM matter_payor x WHERE x.matter_id = m.id)
            """,
            """
            INSERT INTO MATTER_PAYOR (ID, MATTER_ID, PERSON_ID, ADDRESS_ID, SHARE_PERCENT)
            SELECT CASE WHEN (SELECT COUNT(DISTINCT c2.MATTER_ID) FROM BILLING_COVERAGE c2 WHERE c2.ARRANGEMENT_ID = p.ARRANGEMENT_ID) <= 1
                     THEN p.ID ELSE SYS_GUID() END,
                   m.ID, p.PERSON_ID, p.ADDRESS_ID, p.SHARE_PERCENT
            FROM MATTER m JOIN BILLING_ARRANGEMENT_PAYOR p ON p.ARRANGEMENT_ID = COALESCE(
              (SELECT a.ID FROM BILLING_ARRANGEMENT a WHERE a.ID = m.ID),
              (SELECT c.ARRANGEMENT_ID FROM BILLING_COVERAGE c WHERE c.MATTER_ID = m.ID AND c.ITEM_KIND = 'Fees' ORDER BY c.FROM_MONTH DESC, c.ID FETCH FIRST 1 ROW ONLY))
            WHERE NOT EXISTS (SELECT 1 FROM MATTER_PAYOR x WHERE x.MATTER_ID = m.ID)
            """);
        sql("CREATE INDEX IF NOT EXISTS ix_matter_payor_matter_id ON matter_payor (matter_id)", Guarded("CREATE INDEX IX_MATTER_PAYOR_MATTER_ID ON MATTER_PAYOR (MATTER_ID)", -955, -1408));
        sql("CREATE INDEX IF NOT EXISTS ix_matter_payor_person_id ON matter_payor (person_id)", Guarded("CREATE INDEX IX_MATTER_PAYOR_PERSON_ID ON MATTER_PAYOR (PERSON_ID)", -955, -1408));
        sql("ALTER TABLE matter_payor DROP CONSTRAINT IF EXISTS fk_matter_payor_person_address", "BEGIN NULL; END;");
        sql("ALTER TABLE matter_payor ADD CONSTRAINT fk_matter_payor_person_address FOREIGN KEY (person_id, address_id) REFERENCES person_address (person_id, id) DEFERRABLE INITIALLY DEFERRED",
            Guarded("ALTER TABLE MATTER_PAYOR ADD CONSTRAINT FK_MATTER_PAYOR_PERSON_ADDRESS FOREIGN KEY (PERSON_ID, ADDRESS_ID) REFERENCES PERSON_ADDRESS (PERSON_ID, ID) DEFERRABLE INITIALLY DEFERRED", -2275, -2264));

        sql($"DELETE FROM data_issue WHERE entity = 'matter' AND code = '{DuplicatePayorIssue}'", $"DELETE FROM DATA_ISSUE WHERE ENTITY = 'matter' AND CODE = '{DuplicatePayorIssue}'");
        sql("""
            UPDATE matter SET open_data_issues = (SELECT COUNT(*) FROM data_issue i WHERE i.entity = 'matter' AND i.record_id = matter.id AND i.status = 'Open')
            """,
            """
            UPDATE MATTER SET OPEN_DATA_ISSUES = (SELECT COUNT(*) FROM DATA_ISSUE i WHERE i.ENTITY = 'matter' AND i.RECORD_ID = MATTER.ID AND i.STATUS = 'Open')
            """);
        foreach (var table in new[] { "billing_coverage_check_request", "billing_issue", "billing_arrangement_change", "billing_coverage", "billing_arrangement_payor", "billing_arrangement", "billing_counter" })
        {
            migrationBuilder.Sql($"DELETE FROM {table}");
        }
    }

    /// <summary>The open Data Issues count of the Matters with a duplicate-Payor issue, recounted (idempotent).</summary>
    private static string RecountMatterIssues(bool oracle) => oracle
        ? $"""
          UPDATE MATTER SET OPEN_DATA_ISSUES = (SELECT COUNT(*) FROM DATA_ISSUE i WHERE i.ENTITY = 'matter' AND i.RECORD_ID = MATTER.ID AND i.STATUS = 'Open')
          WHERE ID IN (SELECT RECORD_ID FROM DATA_ISSUE WHERE ENTITY = 'matter' AND CODE = '{DuplicatePayorIssue}')
          """
        : $"""
          UPDATE matter SET open_data_issues = (SELECT COUNT(*) FROM data_issue i WHERE i.entity = 'matter' AND i.record_id = matter.id AND i.status = 'Open')
          WHERE id IN (SELECT record_id FROM data_issue WHERE entity = 'matter' AND code = '{DuplicatePayorIssue}')
          """;

    /// <summary>A statement that reads <c>matter_payor</c>, run only while that table exists (a retry after it was dropped skips it).</summary>
    private static string WhilePayorTableExists(string statement, bool oracle) => oracle
        ? Guarded(statement, -942)
        : $"DO $migration$ BEGIN IF to_regclass('matter_payor') IS NOT NULL THEN EXECUTE $q${statement}$q$; END IF; END $migration$";

    /// <summary>An Oracle statement that ignores the errors a run already done raises (e.g. ORA-00942 table missing).</summary>
    internal static string Guarded(string statement, params int[] ignored) =>
        $"BEGIN EXECUTE IMMEDIATE '{statement.Replace("'", "''", StringComparison.Ordinal)}'; " +
        $"EXCEPTION WHEN OTHERS THEN IF SQLCODE NOT IN ({string.Join(", ", ignored)}) THEN RAISE; END IF; END;";
}
