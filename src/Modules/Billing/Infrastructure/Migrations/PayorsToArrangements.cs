using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations;

/// <summary>
/// The <c>BillingArrangements</c> migration's SQL, on both databases (ADR-0045 §4, *Consequences*: "migrations that create one
/// arrangement per existing Matter, covering all kinds, and move its Payors"). <b>Frozen:</b> never edit once released.
/// <list type="number">
/// <item>Cross-module foreign keys (ADR-0031): arrangements to Legal's client, coverage to matter, Payors to person and
/// person_address. A Payor's address is checked to be its own Person's by the application: a composite key would break while
/// Legal merges Persons, since the merge moves addresses before Billing moves the Payors (ADR-0028 §5).</item>
/// <item>One arrangement per Matter, with the Matter's id, named "number – title", code in creation order, the seeded hourly Fee
/// Type if still active, BRL and Portuguese, covering fees, services, expenses and success fees from the Matter's opening month.</item>
/// <item>Its Payors are the Matter's, with their ids, addresses and shares (no data loss); then <c>matter_payor</c> is dropped.
/// Legal migrates before Billing, so the rows are there to copy; Legal's own <c>PayorsMovedToBilling</c> migration only
/// records that the table left its model.</item>
/// <item>The <c>billing-arrangements.edit</c> Permission for the built-in Administrador de faturamento (ADR-0036 §10).</item>
/// </list>
/// </summary>
internal static class PayorsToArrangements
{
    public const string EditPermission = "billing-arrangements.edit";

    private const string Kinds = "SELECT 'Fees' AS kind FROM {0} UNION ALL SELECT 'Services' FROM {0} UNION ALL SELECT 'Expenses' FROM {0} UNION ALL SELECT 'SuccessFees' FROM {0}";

    public static void Up(MigrationBuilder migrationBuilder, bool oracle)
    {
        var sql = (string pg, string ora) => migrationBuilder.Sql(oracle ? ora : pg);

        sql("ALTER TABLE billing_arrangement ADD CONSTRAINT fk_billing_arrangement_client FOREIGN KEY (client_id) REFERENCES client (id) ON DELETE RESTRICT",
            "ALTER TABLE BILLING_ARRANGEMENT ADD CONSTRAINT FK_BILLING_ARRANGEMENT_CLIENT FOREIGN KEY (CLIENT_ID) REFERENCES CLIENT (ID)");
        sql("ALTER TABLE billing_coverage ADD CONSTRAINT fk_billing_coverage_matter FOREIGN KEY (matter_id) REFERENCES matter (id) ON DELETE RESTRICT",
            "ALTER TABLE BILLING_COVERAGE ADD CONSTRAINT FK_BILLING_COVERAGE_MATTER FOREIGN KEY (MATTER_ID) REFERENCES MATTER (ID)");
        sql("ALTER TABLE billing_arrangement_payor ADD CONSTRAINT fk_billing_arrangement_payor_person FOREIGN KEY (person_id) REFERENCES person (id) ON DELETE RESTRICT",
            "ALTER TABLE BILLING_ARRANGEMENT_PAYOR ADD CONSTRAINT FK_BILLING_ARRANGEMENT_PAYOR_PERSON FOREIGN KEY (PERSON_ID) REFERENCES PERSON (ID)");
        sql("ALTER TABLE billing_arrangement_payor ADD CONSTRAINT fk_billing_arrangement_payor_address FOREIGN KEY (address_id) REFERENCES person_address (id) ON DELETE RESTRICT",
            "ALTER TABLE BILLING_ARRANGEMENT_PAYOR ADD CONSTRAINT FK_BILLING_ARRANGEMENT_PAYOR_ADDRESS FOREIGN KEY (ADDRESS_ID) REFERENCES PERSON_ADDRESS (ID)");

        // One arrangement per Matter, keyed by the Matter's id.
        sql($"""
            INSERT INTO billing_arrangement (id, code, name, name_key, client_id, fee_type_id, currency, invoice_language, active,
              created_by, created_at, updated_by, updated_at, version)
            SELECT m.id, CAST(ROW_NUMBER() OVER (ORDER BY m.created_at, m.id) AS varchar(20)),
              LEFT(m.matter_number || ' – ' || m.title, 200), LEFT(LOWER(m.matter_number) || ' – ' || m.normalized_title, 200), m.client_id,
              (SELECT t.id FROM fee_type t WHERE t.id = '{FeeTypesSeed.Hourly}' AND t.active), 'BRL', 'pt-BR', TRUE,
              'migration', CURRENT_TIMESTAMP, 'migration', CURRENT_TIMESTAMP, 0
            FROM matter m
            """,
            $"""
            INSERT INTO BILLING_ARRANGEMENT (ID, CODE, NAME, NAME_KEY, CLIENT_ID, FEE_TYPE_ID, CURRENCY, INVOICE_LANGUAGE, ACTIVE,
              CREATED_BY, CREATED_AT, UPDATED_BY, UPDATED_AT, VERSION)
            SELECT m.ID, TO_CHAR(ROW_NUMBER() OVER (ORDER BY m.CREATED_AT, m.ID)),
              SUBSTR(m.MATTER_NUMBER || N' – ' || m.TITLE, 1, 200), SUBSTR(LOWER(m.MATTER_NUMBER) || N' – ' || m.NORMALIZED_TITLE, 1, 200), m.CLIENT_ID,
              (SELECT t.ID FROM FEE_TYPE t WHERE t.ID = HEXTORAW('{Convert.ToHexString(FeeTypesSeed.Hourly.ToByteArray())}') AND t.ACTIVE = 1), 'BRL', 'pt-BR', 1,
              'migration', SYSTIMESTAMP, 'migration', SYSTIMESTAMP, 0
            FROM MATTER m
            """);
        migrationBuilder.Sql(ListText.BackfillSql(oracle ? "BILLING_ARRANGEMENT" : "billing_arrangement", oracle ? "NAME" : "name", oracle ? "NAME_SEARCH" : "name_search", oracle));
        sql("""
            INSERT INTO billing_counter (counter_key, counter_value)
            SELECT 'arrangement', COUNT(*) FROM billing_arrangement HAVING COUNT(*) > 0
            """,
            """
            INSERT INTO BILLING_COUNTER (COUNTER_KEY, COUNTER_VALUE)
            SELECT 'arrangement', COUNT(*) FROM BILLING_ARRANGEMENT HAVING COUNT(*) > 0
            """);

        // Its coverage: every kind, from the Matter's opening month, open-ended.
        sql($"""
            INSERT INTO billing_coverage (id, arrangement_id, matter_id, item_kind, from_month, to_month, created_by, created_at)
            SELECT gen_random_uuid(), m.id, m.id, k.kind, CAST(date_trunc('month', m.opened_on) AS date), NULL, 'migration', CURRENT_TIMESTAMP
            FROM matter m CROSS JOIN ({string.Format(System.Globalization.CultureInfo.InvariantCulture, Kinds, "(SELECT 1 AS x) one")}) k
            """,
            $"""
            INSERT INTO BILLING_COVERAGE (ID, ARRANGEMENT_ID, MATTER_ID, ITEM_KIND, FROM_MONTH, TO_MONTH, CREATED_BY, CREATED_AT)
            SELECT SYS_GUID(), m.ID, m.ID, k.KIND, SUBSTR(m.OPENED_ON, 1, 7) || '-01', NULL, 'migration', SYSTIMESTAMP
            FROM MATTER m CROSS JOIN ({string.Format(System.Globalization.CultureInfo.InvariantCulture, Kinds, "DUAL")}) k
            """);

        // The Matter's Payors, as they are.
        sql("""
            INSERT INTO billing_arrangement_payor (id, arrangement_id, person_id, address_id, share_percent)
            SELECT p.id, p.matter_id, p.person_id, p.address_id, p.share_percent FROM matter_payor p
            """,
            """
            INSERT INTO BILLING_ARRANGEMENT_PAYOR (ID, ARRANGEMENT_ID, PERSON_ID, ADDRESS_ID, SHARE_PERCENT)
            SELECT p.ID, p.MATTER_ID, p.PERSON_ID, p.ADDRESS_ID, p.SHARE_PERCENT FROM MATTER_PAYOR p
            """);
        sql("""
            INSERT INTO billing_arrangement_change (id, arrangement_id, kind, reason, changed_by, changed_at)
            SELECT gen_random_uuid(), a.id, 'Created', 'Payors moved from the Matter (ADR-0045)', 'migration', CURRENT_TIMESTAMP FROM billing_arrangement a
            """,
            """
            INSERT INTO BILLING_ARRANGEMENT_CHANGE (ID, ARRANGEMENT_ID, KIND, REASON, CHANGED_BY, CHANGED_AT)
            SELECT SYS_GUID(), a.ID, 'Created', 'Payors moved from the Matter (ADR-0045)', 'migration', SYSTIMESTAMP FROM BILLING_ARRANGEMENT a
            """);
        sql("DROP TABLE matter_payor", "DROP TABLE MATTER_PAYOR CASCADE CONSTRAINTS");

        FeeTypesSeed.Grant(migrationBuilder, EditPermission);
    }

    /// <summary>Back to Payors on the Matter: each Matter's Payors are those of the arrangement billing its fees open-ended.</summary>
    public static void Down(MigrationBuilder migrationBuilder, bool oracle)
    {
        migrationBuilder.Sql($"DELETE FROM profile_permission WHERE permission = '{EditPermission}'");
        migrationBuilder.Sql(oracle
            ? """
              CREATE TABLE MATTER_PAYOR (ID RAW(16) NOT NULL, MATTER_ID RAW(16) NOT NULL, PERSON_ID RAW(16) NOT NULL, ADDRESS_ID RAW(16),
                SHARE_PERCENT NUMBER(5,2) NOT NULL, CONSTRAINT PK_MATTER_PAYOR PRIMARY KEY (ID),
                CONSTRAINT FK_MATTER_PAYOR_MATTER_MATTER_ID FOREIGN KEY (MATTER_ID) REFERENCES MATTER (ID) ON DELETE CASCADE,
                CONSTRAINT FK_MATTER_PAYOR_PERSON_PERSON_ID FOREIGN KEY (PERSON_ID) REFERENCES PERSON (ID))
              """
            : """
              CREATE TABLE matter_payor (id uuid NOT NULL, matter_id uuid NOT NULL, person_id uuid NOT NULL, address_id uuid,
                share_percent numeric(5,2) NOT NULL, CONSTRAINT pk_matter_payor PRIMARY KEY (id),
                CONSTRAINT fk_matter_payor_matter_matter_id FOREIGN KEY (matter_id) REFERENCES matter (id) ON DELETE CASCADE,
                CONSTRAINT fk_matter_payor_person_person_id FOREIGN KEY (person_id) REFERENCES person (id))
              """);
        migrationBuilder.Sql(
            "INSERT INTO matter_payor (id, matter_id, person_id, address_id, share_percent) " +
            $"SELECT {(oracle ? "SYS_GUID()" : "gen_random_uuid()")}, c.matter_id, p.person_id, p.address_id, p.share_percent " +
            "FROM billing_arrangement_payor p JOIN billing_coverage c ON c.arrangement_id = p.arrangement_id " +
            "WHERE c.item_kind = 'Fees' AND c.to_month IS NULL");
    }
}
