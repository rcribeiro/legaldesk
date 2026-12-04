using Microsoft.EntityFrameworkCore.Migrations;

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations;

/// <summary>
/// The raw parts of the <c>DraftInvoices</c> migration on both databases (docs/specs/invoices.md §3.13, §3.4.2). <b>Frozen:</b> never
/// edit once released.
/// <list type="bullet">
/// <item>The cross-module keys from <c>draft_invoice.client_id</c> to Legal's <c>client</c> and <c>office_id</c> to its <c>office</c> (ADR-0031).</item>
/// <item>The built-in grants (invoices.md §3.13, owner decision O4): the Faturista and the Administrador de faturamento get
/// <c>prebills.forward</c>, <c>invoices.view</c> and every <c>draft-invoices.*</c>; the Administrador financeiro gets <c>invoices.view</c>;
/// the Sócio revisor gets none (it sees the documents of its own Pre-bills by the visibility rule). As
/// <see cref="PrebillReviewPermissionsSql"/>: a Profiles history row by "system" first, then the grants; the Administrator has every
/// Permission already. <c>Down</c> revokes only these grants on the built-in Profiles.</item>
/// </list>
/// </summary>
internal static class DraftInvoicesSql
{
    private const string Forward = "prebills.forward";
    private const string View = "invoices.view";
    private const string Issue = "draft-invoices.issue";
    private const string Approve = "draft-invoices.approve";
    private const string Cancel = "draft-invoices.cancel";

    private static readonly (string Key, string[] Grant)[] Grants =
    [
        ("billing-clerk", [Forward, View, Issue, Approve, Cancel]),
        ("billing-admin", [Forward, View, Issue, Approve, Cancel]),
        ("finance-admin", [View]),
    ];

    public static void Up(MigrationBuilder migrationBuilder, bool oracle)
    {
        migrationBuilder.Sql(oracle
            ? "ALTER TABLE DRAFT_INVOICE ADD CONSTRAINT FK_DRAFT_INVOICE_CLIENT FOREIGN KEY (CLIENT_ID) REFERENCES CLIENT (ID)"
            : "ALTER TABLE draft_invoice ADD CONSTRAINT fk_draft_invoice_client FOREIGN KEY (client_id) REFERENCES client (id)");
        migrationBuilder.Sql(oracle
            ? "ALTER TABLE DRAFT_INVOICE ADD CONSTRAINT FK_DRAFT_INVOICE_OFFICE FOREIGN KEY (OFFICE_ID) REFERENCES OFFICE (ID)"
            : "ALTER TABLE draft_invoice ADD CONSTRAINT fk_draft_invoice_office FOREIGN KEY (office_id) REFERENCES office (id)");

        foreach (var (key, grant) in Grants)
        {
            var missing = string.Join(" OR ", grant.Select(p => "NOT " + Has("p.id", p)));
            var detail = string.Join(" || ", grant.Select(p => $"CASE WHEN NOT {Has("p.id", p)} THEN '+{p} ' ELSE '' END")) + " || '(draft-invoices)'";
            migrationBuilder.Sql(
                "INSERT INTO access_change (id, occurred_at, changed_by, kind, profile_id, profile_name, login, detail) " +
                $"SELECT {(oracle ? "SYS_GUID()" : "gen_random_uuid()")}, CURRENT_TIMESTAMP, 'system', 'ProfileChanged', p.id, p.name, NULL, {detail} " +
                $"FROM profile p WHERE p.built_in_key = '{key}' AND p.all_permissions = {(oracle ? "0" : "FALSE")} AND ({missing})");
            foreach (var permission in grant)
            {
                migrationBuilder.Sql(
                    $"INSERT INTO profile_permission (profile_id, permission) SELECT p.id, '{permission}' FROM profile p " +
                    $"WHERE p.built_in_key = '{key}' AND p.all_permissions = {(oracle ? "0" : "FALSE")} AND NOT {Has("p.id", permission)}");
            }
        }
    }

    public static void Down(MigrationBuilder migrationBuilder, bool oracle)
    {
        foreach (var (key, grant) in Grants)
        {
            foreach (var permission in grant)
            {
                migrationBuilder.Sql(
                    $"DELETE FROM profile_permission WHERE permission = '{permission}' AND profile_id IN (SELECT id FROM profile WHERE built_in_key = '{key}')");
            }
        }

        migrationBuilder.Sql(oracle ? "ALTER TABLE DRAFT_INVOICE DROP CONSTRAINT FK_DRAFT_INVOICE_OFFICE" : "ALTER TABLE draft_invoice DROP CONSTRAINT fk_draft_invoice_office");
        migrationBuilder.Sql(oracle ? "ALTER TABLE DRAFT_INVOICE DROP CONSTRAINT FK_DRAFT_INVOICE_CLIENT" : "ALTER TABLE draft_invoice DROP CONSTRAINT fk_draft_invoice_client");
    }

    private static string Has(string profileId, string permission) =>
        $"EXISTS (SELECT 1 FROM profile_permission pp WHERE pp.profile_id = {profileId} AND pp.permission = '{permission}')";
}
