using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Application.Prebills;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Platform.Exports.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;

namespace LegalDesk.Modules.Billing.Api;

/// <summary>Billing Arrangements as an Export (ADR-0048 §2): the query string of <c>GET /api/billing-arrangements</c>.</summary>
internal sealed class BillingArrangementExportSource(BillingArrangementService service) : IListExportSource
{
    public string Key => "billing-arrangements";

    public string FileStem => "regras-de-faturamento";

    public IReadOnlyDictionary<string, string> Names { get; } =
        new Dictionary<string, string> { ["pt-BR"] = "Regras de faturamento", ["en"] = "Billing arrangements", ["es"] = "Acuerdos de facturación" };

    /// <summary>The list's read gate (docs/specs/access-by-permission.md §3.3): an export needs what the screen needs.</summary>
    public IReadOnlyList<string> Permissions => BillingArrangementEndpoints.ReadPermissions;

    public async Task<ListExportPlan> PrepareAsync(string query, ExportActor actor, CancellationToken cancellationToken)
    {
        var q = new ListQueryString(query);
        var arrangements = new ArrangementQuery(q.Id("clientId"), q.Id("feeTypeId"), q.Id("matterId"), q.Text("search"), q.Enum<ArrangementStatus>("status"), null, 1);
        if (!BillingArrangementService.Fields.TryParse(q.Text("sort"), q.All("f"), out var criteria, out var problems) || q.Problems.Count > 0)
        {
            return ListExportPlan.Invalid([.. problems, .. q.Problems]);
        }

        // Amounts only with billing.view-amounts (billing-methods-m3.md §3.8): their columns are left out, and sorting or filtering by one is refused.
        var amounts = actor.Can(LegalDesk.Platform.Identity.Contracts.Permissions.BillingViewAmounts);
        if (BillingArrangementService.AmountProblems(criteria, amounts) is { Count: > 0 } hidden)
        {
            return ListExportPlan.Invalid(hidden);
        }

        return new(await service.ExportAsync(arrangements, criteria, amounts, cancellationToken), []);
    }
}

/// <summary>Fee Types as an Export: the query string of <c>GET /api/fee-types</c> (a short list, read whole).</summary>
internal sealed class FeeTypeExportSource(FeeTypeService service) : IListExportSource
{
    public string Key => "fee-types";

    public string FileStem => "tipos-de-honorario";

    public IReadOnlyDictionary<string, string> Names { get; } =
        new Dictionary<string, string> { ["pt-BR"] = "Tipos de honorário", ["en"] = "Fee types", ["es"] = "Tipos de honorarios" };

    /// <summary>The list's read gate (docs/specs/access-by-permission.md §3.3): an export needs what the screen needs.</summary>
    public IReadOnlyList<string> Permissions => BillingArrangementEndpoints.ReadPermissions;

    public async Task<ListExportPlan> PrepareAsync(string query, ExportActor actor, CancellationToken cancellationToken)
    {
        var q = new ListQueryString(query);
        var active = q.Boolean("active");
        if (!FeeTypeService.Fields.TryParse(q.Text("sort"), q.All("f"), out var criteria, out var problems) || q.Problems.Count > 0)
        {
            return ListExportPlan.Invalid([.. problems, .. q.Problems]);
        }

        return new(await service.ExportAsync(active, criteria, cancellationToken), []);
    }
}

/// <summary>Billing Issues as an Export (ADR-0048 §2): the query string of <c>GET /api/billing-issues</c>, for <c>billing-issues.view</c>.</summary>
internal sealed class BillingIssueExportSource(BillingIssueService service) : IListExportSource
{
    public string Key => "billing-issues";

    public string FileStem => "pendencias-de-faturamento";

    public IReadOnlyDictionary<string, string> Names { get; } =
        new Dictionary<string, string> { ["pt-BR"] = "Pendências de faturamento", ["en"] = "Billing issues", ["es"] = "Pendientes de facturación" };

    public IReadOnlyList<string> Permissions => [LegalDesk.Platform.Identity.Contracts.Permissions.BillingIssuesView];

    public async Task<ListExportPlan> PrepareAsync(string query, ExportActor actor, CancellationToken cancellationToken)
    {
        var q = new ListQueryString(query);
        var issues = new BillingIssueQuery(q.Enum<BillingIssueState>("state"), q.Text("code"), q.Id("clientId"), q.Id("matterId"), q.Id("arrangementId"),
            q.Id("batchId"), null, 1);
        if (!BillingIssueService.Fields.TryParse(q.Text("sort"), q.All("f"), out var criteria, out var problems) || q.Problems.Count > 0)
        {
            return ListExportPlan.Invalid([.. problems, .. q.Problems]);
        }

        return new(await service.ExportAsync(issues, criteria, cancellationToken), []);
    }
}

/// <summary>Rate Tables as an Export: the query string of <c>GET /api/rate-tables</c>, for <c>rates.view</c> (a short list, read whole).</summary>
internal sealed class RateTableExportSource(RateTableService service) : IListExportSource
{
    public string Key => "rate-tables";

    public string FileStem => "tabelas-de-honorarios";

    public IReadOnlyDictionary<string, string> Names { get; } =
        new Dictionary<string, string> { ["pt-BR"] = "Tabelas de honorários", ["en"] = "Rate tables", ["es"] = "Tarifarios" };

    public IReadOnlyList<string> Permissions => [LegalDesk.Platform.Identity.Contracts.Permissions.RatesView, LegalDesk.Platform.Identity.Contracts.Permissions.RatesEdit];

    public async Task<ListExportPlan> PrepareAsync(string query, ExportActor actor, CancellationToken cancellationToken)
    {
        var q = new ListQueryString(query);
        var active = q.Boolean("active");
        if (!RateTableService.Fields.TryParse(q.Text("sort"), q.All("f"), out var criteria, out var problems) || q.Problems.Count > 0)
        {
            return ListExportPlan.Invalid([.. problems, .. q.Problems]);
        }

        return new(await service.ExportAsync(active, criteria, cancellationToken), []);
    }
}

/// <summary>Rate Rules as an Export: the query string of <c>GET /api/rate-rules</c>, for <c>rates.view</c>.</summary>
internal sealed class RateRuleExportSource(RateRuleService service) : IListExportSource
{
    public string Key => "rate-rules";

    public string FileStem => "excecoes-de-honorarios";

    public IReadOnlyDictionary<string, string> Names { get; } =
        new Dictionary<string, string> { ["pt-BR"] = "Exceções de honorários", ["en"] = "Rate exceptions", ["es"] = "Excepciones de tarifa" };

    public IReadOnlyList<string> Permissions => [LegalDesk.Platform.Identity.Contracts.Permissions.RatesView, LegalDesk.Platform.Identity.Contracts.Permissions.RatesEdit];

    public async Task<ListExportPlan> PrepareAsync(string query, ExportActor actor, CancellationToken cancellationToken)
    {
        var q = new ListQueryString(query);
        var rules = new RateRuleQuery(q.Enum<RateScope>("scopeKind"), q.Id("scopeId"), q.Id("targetId"), null, q.Enum<RateRuleStatus>("status"), 1);
        if (!RateRuleService.Fields.TryParse(q.Text("sort"), q.All("f"), out var criteria, out var problems) || q.Problems.Count > 0)
        {
            return ListExportPlan.Invalid([.. problems, .. q.Problems]);
        }

        return new(await service.ExportAsync(rules, criteria, cancellationToken), []);
    }
}

/// <summary>
/// Pre-bills as an Export (docs/specs/prebill-emission.md §3.11): the query string of <c>GET /api/prebills</c>, for
/// <c>prebills.view</c>; amounts only with <c>billing.view-amounts</c>.
/// </summary>
internal sealed class PrebillExportSource(PrebillExports exports) : IListExportSource
{
    public string Key => "prebills";

    public string FileStem => "pre-faturas";

    public IReadOnlyDictionary<string, string> Names { get; } =
        new Dictionary<string, string> { ["pt-BR"] = "Pré-faturas", ["en"] = "Pre-bills", ["es"] = "Prefacturas" };

    public IReadOnlyList<string> Permissions => [LegalDesk.Platform.Identity.Contracts.Permissions.PrebillsView];

    public async Task<ListExportPlan> PrepareAsync(string query, ExportActor actor, CancellationToken cancellationToken)
    {
        var q = new ListQueryString(query);
        // The number filter and the order, as the list reads them (PrebillService.Fields).
        if (!PrebillService.Fields.TryParse(q.Text("sort"), q.All("f"), out var criteria, out var listProblems))
        {
            return ListExportPlan.Invalid(listProblems);
        }

        var prebills = new PrebillQuery(q.Enum<PrebillState>("state"), q.Id("clientId"), q.Id("arrangementId"), q.Id("batchId"), q.Id("billingAttorneyId"),
            q.Date("feesTo"), null, 1, Tab: q.Text("tab") is PrebillService.ReviewedTab or PrebillService.ForwardedTab or PrebillService.DraftIssuedTab
                or PrebillService.InvoicedTab ? q.Text("tab") : null, Criteria: criteria);
        if (q.Problems.Count > 0)
        {
            return ListExportPlan.Invalid(q.Problems);
        }

        return new(await exports.PrebillsAsync(prebills, actor.Can(PrebillService.ViewAmounts), cancellationToken), []);
    }
}

/// <summary>
/// A Pre-bill's lines (<c>prebillId=</c>) or a batch's (<c>batchId=</c>) as an Export, in the Pre-bill page's order; rates and values only
/// with <c>billing.view-amounts</c>. Who may export is who may read the Pre-bill (<see cref="PrebillExportVisibility"/>).
/// </summary>
internal sealed class PrebillLineExportSource(PrebillExports exports, Application.Prebills.PrebillService prebills) : IListExportSource
{
    public string Key => "prebill-lines";

    public string FileStem => "lancamentos-da-pre-fatura";

    public IReadOnlyDictionary<string, string> Names { get; } =
        new Dictionary<string, string> { ["pt-BR"] = "Lançamentos da pré-fatura", ["en"] = "Pre-bill entries", ["es"] = "Registros de la prefactura" };

    public IReadOnlyList<string> Permissions => PrebillExportVisibility.Permissions;

    public async Task<ListExportPlan> PrepareAsync(string query, ExportActor actor, CancellationToken cancellationToken)
    {
        var q = new ListQueryString(query);
        var prebillId = q.Id("prebillId");
        var batchId = q.Id("batchId");
        if (q.Problems.Count > 0)
        {
            return ListExportPlan.Invalid(q.Problems);
        }

        if (prebillId is null == batchId is null)
        {
            return ListExportPlan.Invalid([new ListProblem("prebillId", "one-of", "Choose one Pre-bill or one batch.")]);
        }

        if (await PrebillExportVisibility.RefusedAsync(prebills, prebillId, actor, cancellationToken) is { } refused)
        {
            return refused;
        }

        return new(await exports.LinesAsync(prebillId, batchId, actor.Can(PrebillService.ViewAmounts), cancellationToken), []);
    }
}

/// <summary>
/// A Pre-bill's per-Professional summary (<c>prebillId=</c>) as an Export, the rows of its Profissionais tab in the same order, with the
/// totals in none (a spreadsheet adds them), for who may read the Pre-bill (<see cref="PrebillExportVisibility"/>); rate, values and the
/// value share only with <c>billing.view-amounts</c>, the share of the hours without (prebill-review-ux-v2.md §3.1). At most a few
/// thousand rows, in memory.
/// </summary>
internal sealed class PrebillProfessionalExportSource(Application.Prebills.PrebillService prebills) : IListExportSource
{
    public string Key => "prebill-professionals";

    public string FileStem => "profissionais-da-pre-fatura";

    public IReadOnlyDictionary<string, string> Names { get; } =
        new Dictionary<string, string> { ["pt-BR"] = "Profissionais da pré-fatura", ["en"] = "Pre-bill timekeepers", ["es"] = "Profesionales de la prefactura" };

    public IReadOnlyList<string> Permissions => PrebillExportVisibility.Permissions;

    public async Task<ListExportPlan> PrepareAsync(string query, ExportActor actor, CancellationToken cancellationToken)
    {
        var q = new ListQueryString(query);
        var prebillId = q.Id("prebillId");
        if (q.Problems.Count > 0)
        {
            return ListExportPlan.Invalid(q.Problems);
        }

        if (prebillId is null)
        {
            return ListExportPlan.Invalid([new ListProblem("prebillId", "required", "Choose a Pre-bill.")]);
        }

        if (await PrebillExportVisibility.RefusedAsync(prebills, prebillId, actor, cancellationToken) is { } refused)
        {
            return refused;
        }

        var amounts = actor.Can(Application.Prebills.PrebillService.ViewAmounts);
        // The tab's sort and filter (psort, pf on the screen), so the file holds the rows the User sees (ux-v2 §6 "Other grids").
        if (!Application.Prebills.PrebillService.ProfessionalFieldsFor(amounts).TryParse(q.Text("sort"), q.All("f"), out var criteria, out var problems))
        {
            return ListExportPlan.Invalid(problems);
        }

        var all = await prebills.ProfessionalRowsAsync(prebillId.Value, amounts, cancellationToken);
        var rows = all is { } found ? Application.Prebills.PrebillService.ArrangeProfessionals(found, criteria, amounts).Rows : [];
        return new(ListExport.Of(rows.Count, () => rows.ToAsyncEnumerable(), [
            ("category", r => r.CategoryName), ("initials", r => r.Initials), ("professional_name", r => r.Name),
            ("rate", r => r.Rate), ("rate_currency", r => r.RateCurrency), ("lines", r => r.Lines),
            ("worked_hours", r => LegalDesk.Modules.TimeExpense.Contracts.Durations.ToDecimalHours(r.WorkedMinutes)), ("worked_value", r => r.WorkedValue),
            ("billable_hours", r => LegalDesk.Modules.TimeExpense.Contracts.Durations.ToDecimalHours(r.Minutes)), ("value", r => r.Value),
            ("share_percent", r => r.Share)]), []);
    }
}

/// <summary>
/// Draft Invoices as an Export (docs/specs/invoices.md §3.14): the query string of <c>GET /api/draft-invoices</c>, for <c>invoices.view</c>;
/// amounts only with <c>billing.view-amounts</c>.
/// </summary>
internal sealed class DraftInvoiceExportSource(Application.Invoices.DraftInvoiceExports exports) : IListExportSource
{
    public string Key => "draft-invoices";

    public string FileStem => "minutas";

    public IReadOnlyDictionary<string, string> Names { get; } =
        new Dictionary<string, string> { ["pt-BR"] = "Minutas", ["en"] = "Draft invoices", ["es"] = "Borradores de factura" };

    public IReadOnlyList<string> Permissions => [LegalDesk.Platform.Identity.Contracts.Permissions.InvoicesView];

    public async Task<ListExportPlan> PrepareAsync(string query, ExportActor actor, CancellationToken cancellationToken)
    {
        var q = new ListQueryString(query);
        var drafts = new Application.Invoices.DraftInvoiceQuery(q.Text("tab"), q.Id("clientId"), q.Id("arrangementId"), q.Id("officeId"), q.Id("billingAttorneyId"),
            q.Id("prebillId"), q.Date("from"), q.Date("to"), long.TryParse(q.Text("number"), out var n) ? n : null, null, 1);
        if (q.Problems.Count > 0)
        {
            return ListExportPlan.Invalid(q.Problems);
        }

        return new(await exports.DraftsAsync(drafts, actor.Can(PrebillService.ViewAmounts), cancellationToken), []);
    }
}

/// <summary>
/// Who may export a Pre-bill's lines or its per-Professional summary: exactly who may read them on screen (the endpoints' <c>Visible</c>
/// filter, <see cref="Application.Prebills.PrebillService.MaySeeAsync"/>): <c>prebills.view</c> or a review Permission, or a Section
/// Reviewer of one of its sections. So the sources declare no Permission and refuse here instead; a batch's lines span Pre-bills, so they
/// need a Permission that sees them all. The worker prepares a large Export again with the same check.
/// </summary>
internal static class PrebillExportVisibility
{
    public static IReadOnlyList<string> Permissions => [];

    /// <summary>The refusal (<c>prebill-not-visible</c>, as the endpoints answer), or null when <paramref name="actor"/> may read it.</summary>
    public static async Task<ListExportPlan?> RefusedAsync(Application.Prebills.PrebillService prebills, Guid? prebillId, ExportActor actor, CancellationToken ct)
    {
        var who = new Application.Actor(actor.Login, actor.Permissions);
        var visible = prebillId is { } id ? await prebills.MaySeeAsync(id, who, ct) : Application.Prebills.PrebillService.MaySeeAll(who);
        return visible
            ? null
            : ListExportPlan.Invalid([new ListProblem(prebillId is null ? "batchId" : "prebillId", "prebill-not-visible", "Your profile doesn't allow seeing this prebill.")]);
    }
}

/// <summary>
/// Invoices as an Export (docs/specs/invoices.md §3.4.5): the query string of <c>GET /api/invoices</c> (tab, sort, filters). Who sees which
/// Invoice is the list's rule (§3.13), so the source declares no Permission and the rows are the ones the screen shows that User.
/// </summary>
internal sealed class InvoiceExportSource(Application.Invoices.InvoiceService service) : IListExportSource
{
    public string Key => "invoices";

    public string FileStem => "faturas";

    public IReadOnlyDictionary<string, string> Names { get; } =
        new Dictionary<string, string> { ["pt-BR"] = "Faturas", ["en"] = "Invoices", ["es"] = "Facturas" };

    public IReadOnlyList<string> Permissions => [];

    public async Task<ListExportPlan> PrepareAsync(string query, ExportActor actor, CancellationToken cancellationToken)
    {
        var q = new ListQueryString(query);
        if (!Application.Invoices.InvoiceService.Fields.TryParse(q.Text("sort"), q.All("f"), out var criteria, out var problems) || q.Problems.Count > 0)
        {
            return ListExportPlan.Invalid([.. problems, .. q.Problems]);
        }

        var who = new Actor(actor.Login, actor.Permissions);
        if (Application.Invoices.InvoiceService.NotPermitted(criteria, who) is { Count: > 0 } refused)
        {
            return ListExportPlan.Invalid(refused);
        }

        return new(await service.ExportAsync(new Application.Invoices.InvoiceQuery(InvoiceEndpoints.Tab(q.Text("tab")), null, 1), criteria, who, cancellationToken), []);
    }
}
