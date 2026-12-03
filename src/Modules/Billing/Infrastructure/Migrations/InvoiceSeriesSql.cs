using Microsoft.EntityFrameworkCore.Migrations;

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations;

/// <summary>
/// The raw parts of the <c>InvoiceSeries</c> migration on both databases (docs/specs/invoices.md §3.3, §3.13). <b>Frozen:</b> never
/// edit once released.
/// <list type="bullet">
/// <item>the cross-module key from <c>invoice_series.office_id</c> to Legal's <c>office</c> (ADR-0031), and the history's key to its series;</item>
/// <item><c>invoice-series.manage</c> for the built-in Administrador de faturamento, if the Tenant still has it, as
/// <see cref="PrebillBatchesRunGrantSql"/>: a Profiles history row by "system" first, then the grant; the Administrator has every
/// Permission already. <c>Down</c> appends a compensating history row and revokes exactly the grant this migration made.</item>
/// </list>
/// </summary>
internal static class InvoiceSeriesSql
{
    private const string Manage = "invoice-series.manage";
    private const string UpTag = "(invoice-series-2026-12-03)";
    private const string DownTag = "(invoice-series-2026-12-03-undone)";

    public static void Up(MigrationBuilder migrationBuilder, bool oracle)
    {
        migrationBuilder.Sql(oracle
            ? "ALTER TABLE INVOICE_SERIES ADD CONSTRAINT FK_INVOICE_SERIES_OFFICE FOREIGN KEY (OFFICE_ID) REFERENCES OFFICE (ID)"
            : "ALTER TABLE invoice_series ADD CONSTRAINT fk_invoice_series_office FOREIGN KEY (office_id) REFERENCES office (id) ON DELETE RESTRICT");
        migrationBuilder.Sql(oracle
            ? "ALTER TABLE INVOICE_SERIES_CHANGE ADD CONSTRAINT FK_INVOICE_SERIES_CHANGE_SERIES FOREIGN KEY (SERIES_ID) REFERENCES INVOICE_SERIES (ID)"
            : "ALTER TABLE invoice_series_change ADD CONSTRAINT fk_invoice_series_change_series FOREIGN KEY (series_id) REFERENCES invoice_series (id) ON DELETE RESTRICT");
        migrationBuilder.Sql(
            "INSERT INTO access_change (id, occurred_at, changed_by, kind, profile_id, profile_name, login, detail) " +
            $"SELECT {NewId(oracle)}, CURRENT_TIMESTAMP, 'system', 'ProfileChanged', p.id, p.name, NULL, '+{Manage} {UpTag}' " +
            $"FROM profile p WHERE p.built_in_key = 'billing-admin' AND p.all_permissions = {(oracle ? "0" : "FALSE")} AND NOT {Has("p.id")}");
        migrationBuilder.Sql(
            $"INSERT INTO profile_permission (profile_id, permission) SELECT p.id, '{Manage}' FROM profile p " +
            $"WHERE p.id IN ({Latest(UpTag)}) AND NOT {Has("p.id")}");
    }

    public static void Down(MigrationBuilder migrationBuilder, bool oracle)
    {
        migrationBuilder.Sql(
            "INSERT INTO access_change (id, occurred_at, changed_by, kind, profile_id, profile_name, login, detail) " +
            $"SELECT {NewId(oracle)}, CURRENT_TIMESTAMP, 'system', 'ProfileChanged', p.id, p.name, NULL, '-{Manage} {DownTag}' " +
            $"FROM profile p WHERE p.id IN ({Latest(UpTag)}) AND {Has("p.id")}");
        migrationBuilder.Sql($"DELETE FROM profile_permission WHERE permission = '{Manage}' AND profile_id IN ({Latest(DownTag)})");
    }

    private static string Latest(string tag) =>
        $"SELECT m.profile_id FROM access_change m WHERE m.changed_by = 'system' AND m.detail LIKE '%{tag}' " +
        "AND NOT EXISTS (SELECT 1 FROM access_change n WHERE n.profile_id = m.profile_id AND n.changed_by = 'system' " +
        $"AND (n.detail LIKE '%{UpTag}' OR n.detail LIKE '%{DownTag}') AND n.occurred_at > m.occurred_at)";

    private static string Has(string profileId) =>
        $"EXISTS (SELECT 1 FROM profile_permission h WHERE h.profile_id = {profileId} AND h.permission = '{Manage}')";

    private static string NewId(bool oracle) => oracle ? "SYS_GUID()" : "gen_random_uuid()";
}
