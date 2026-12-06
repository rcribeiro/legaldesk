using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Application.Prebills;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Modules.Billing.Application.Invoices;

/// <summary>
/// The Faturas list and the Invoice page (docs/specs/invoices.md §3.4.5, §3.14, §3.15): status tabs with counts and the totals per
/// currency, the list's fields (advanced filter and sort, keyset pages, never OFFSET), its export, and an Invoice's header, Matters and
/// history. Visibility is a Draft Invoice's (§3.13). Without <c>billing.view-amounts</c> every money field is null.
/// </summary>
internal sealed class InvoiceService(
    BillingDbContext db, IClientDirectory clients, IMatterDirectory matters, IProfessionalDirectory professionals, IReferenceLists referenceLists,
    ITenantScopeFactory scopes, ITenantContext tenant, InvoiceLimits limits)
{

    public const string IssuedTab = "issued";
    public const string CanceledTab = "canceled";

    /// <summary>
    /// The list's fields (§3.14 "List fields"). Sorted only where an index serves the keyset (issue date, number, due date); the Payor's
    /// name is neither filtered nor sorted (no index over millions of Invoices; §3.4.5), the net is filtered but not sorted.
    /// </summary>
    public static readonly ListFields<Invoice> Fields = new ListFields<Invoice>()
        .Number("number", i => i.Number)
        .Reference("seriesId", i => i.SeriesId)
        .Enum("seriesKind", i => i.SeriesKind, sortable: false)
        .Reference("officeId", i => i.OfficeId)
        .Reference("clientId", i => i.ClientId)
        .Reference("arrangementId", i => i.ArrangementId)
        .Reference("billingAttorneyId", i => i.BillingAttorneyId)
        .Date("issueDate", i => i.IssueDate)
        .Date("dueDate", i => i.DueDate)
        .Code("currency", i => i.Currency, sortable: false)
        .Number("gross", i => i.Gross, sortable: false)
        .Number("discounts", i => i.Discounts, sortable: false)
        .Number("net", i => i.Net, sortable: false)
        .Code("payorCurrency", i => i.PayorCurrency, sortable: false)
        .Number("netPayorCurrency", i => i.NetPayorCurrency, sortable: false)
        .Enum("state", i => i.State, sortable: false)
        .Number("prebillNumber", i => i.PrebillNumber, sortable: false)
        .ThenBy(i => i.Id)
        .SortByDefault("-issueDate");

    /// <summary>The fields that hold amounts: refused without <c>billing.view-amounts</c> (ADR-0036 §11).</summary>
    private static readonly HashSet<string> AmountFields = new(["gross", "discounts", "net", "netPayorCurrency"], StringComparer.OrdinalIgnoreCase);

    /// <summary>A filter or sort on an amount without <c>billing.view-amounts</c>: 422 <c>field-not-permitted</c>.</summary>
    public static IReadOnlyList<ListProblem> NotPermitted(ListCriteria<Invoice> criteria, Actor actor) =>
        actor.Can(PrebillService.ViewAmounts)
            ? []
            : criteria.Conditions.Where(c => AmountFields.Contains(c.Field.Name))
                .Select(c => new ListProblem("f", "field-not-permitted", $"Your profile can't filter by '{c.Field.Name}'.")).ToList();

    /// <summary>The Invoices the User may see (§3.13, as a Draft Invoice's): every one, or their billing attorney's and reviewed Pre-bills'.</summary>
    internal async Task<IQueryable<Invoice>> VisibleAsync(Actor actor, CancellationToken ct) =>
        Visible(db, actor, DraftInvoiceService.MaySeeAll(actor) ? null : await professionals.OfLoginAsync(actor.Login, ct));

    /// <summary>The visibility predicate on <paramref name="context"/>; <paramref name="me"/> is the User's Professional when they don't see all.</summary>
    private static IQueryable<Invoice> Visible(BillingDbContext context, Actor actor, Guid? me)
    {
        var all = context.Invoices.AsNoTracking();
        if (DraftInvoiceService.MaySeeAll(actor))
        {
            return all;
        }

        if (me is not { } m)
        {
            return all.Where(i => false);
        }

        return PrebillReviewerRights.ActsAsReviewer(actor)
            ? all.Where(i => i.BillingAttorneyId == m || context.PrebillReviewers.Any(r => r.ProfessionalId == m && r.PrebillId == i.PrebillId))
            : all.Where(i => i.BillingAttorneyId == m);
    }

    private static IQueryable<Invoice> InTab(IQueryable<Invoice> query, string? tab) => tab switch
    {
        IssuedTab => query.Where(i => i.State == InvoiceState.Issued),
        CanceledTab => query.Where(i => i.State == InvoiceState.Canceled),
        _ => query,
    };

    public async Task<InvoicePage> ListAsync(InvoiceQuery q, ListCriteria<Invoice> criteria, Actor actor, CancellationToken ct)
    {
        var pageSize = Math.Clamp(q.PageSize, 25, 100);
        var filtered = criteria.Filter(await VisibleAsync(actor, ct));
        var query = InTab(filtered, q.Tab);
        var amounts = actor.Can(PrebillService.ViewAmounts);

        // With the first page only (the screen keeps them while paging): the tabs' counts, one grouped count over at most
        // CountMaxRows + 1 of the filter's Invoices (a bounded read at any volume; above it every count is "at least", §3.4.5, §4);
        // the tab's totals per currency, one grouped sum, only when the counts are exact (the filter holds at most CountMaxRows).
        InvoiceCounts? counts = null;
        IReadOnlyList<InvoiceTotal>? totals = null;
        var totalsCapped = false;
        if (q.After is null)
        {
            var cap = limits.CountMaxRows;
            var byState = await filtered.Select(i => i.State).Take(cap + 1).GroupBy(s => s).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
            int Of(InvoiceState s) => byState.Where(x => x.Key == s).Sum(x => x.Count);
            var sampled = byState.Sum(x => x.Count);
            var atLeast = sampled > cap;
            counts = new InvoiceCounts(Of(InvoiceState.Issued), Of(InvoiceState.Canceled), Math.Min(sampled, cap)) { AtLeast = atLeast };
            var inTab = q.Tab switch { IssuedTab => counts.Issued, CanceledTab => counts.Canceled, _ => counts.All };
            if (atLeast)
            {
                totalsCapped = true;
            }
            else if (inTab > 0)
            {
                totals = (await query.GroupBy(i => i.Currency)
                        .Select(g => new { Currency = g.Key, Count = g.Count(), Gross = g.Sum(i => i.Gross), Discounts = g.Sum(i => i.Discounts), Net = g.Sum(i => i.Net) })
                        .ToListAsync(ct))
                    .OrderBy(t => t.Currency, StringComparer.Ordinal)
                    .Select(t => new InvoiceTotal(t.Currency, t.Count, amounts ? t.Gross : null, amounts ? t.Discounts : null, amounts ? t.Net : null)).ToList();
            }
            else
            {
                totals = [];
            }
        }

        var keyset = await criteria.PageAsync(query, db.Database, i => i, q.After, pageSize, ct);
        // The list screen shows no billing attorney: the row leaves the name out and saves the Professional lookup (§4 budget).
        return new InvoicePage(await DescribeAsync(keyset.Items, amounts, attorneys: false, ct), keyset.Next, pageSize, counts, totals, totalsCapped);
    }

    /// <summary>Every Invoice the list shows with these filters and tab, in its order, as a CSV export (ADR-0048).</summary>
    public async Task<ListExport> ExportAsync(InvoiceQuery q, ListCriteria<Invoice> criteria, Actor actor, CancellationToken ct)
    {
        var count = await InTab(criteria.Filter(await VisibleAsync(actor, ct)), q.Tab).CountAsync(ct);
        var amounts = actor.Can(PrebillService.ViewAmounts);
        return ListExport.Of(count, () => StreamAsync(q, criteria, actor, amounts, ct), [
            ("number", r => r.Number), ("prefix", r => r.Prefix), ("series_kind", r => r.SeriesKind), ("office", r => r.OfficeName),
            ("client_code", r => r.Client.Code), ("client_name", r => r.Client.Name),
            ("arrangement_code", r => r.Arrangement?.Code), ("arrangement_name", r => r.Arrangement?.Name),
            ("payor", r => r.PayorName), ("billing_attorney", r => r.BillingAttorneyName),
            ("issue_date", r => r.IssueDate), ("due_date", r => r.DueDate), ("currency", r => r.Currency),
            ("gross", r => r.Gross), ("discounts", r => r.Discounts), ("net", r => r.Net),
            ("payor_currency", r => r.PayorCurrency), ("net_payor_currency", r => r.NetPayorCurrency),
            ("state", r => r.State), ("prebill_number", r => r.PrebillNumber)]);
    }

    /// <summary>
    /// One ordered query read forward-only (ADR-0048 §5) on a context of its own, since describing a page reads through this service's
    /// context while the reader is open; pages of 500 are described with one call per directory.
    /// </summary>
    private async IAsyncEnumerable<InvoiceRow> StreamAsync(
        InvoiceQuery q, ListCriteria<Invoice> criteria, Actor actor, bool amounts, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var me = DraftInvoiceService.MaySeeAll(actor) ? null : await professionals.OfLoginAsync(actor.Login, ct);
        await using var scope = scopes.CreateTenantScope(tenant.Slug ?? throw new InvalidOperationException("No Tenant is set."));
        var reader = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var source = Visible(reader, actor, me); // the same visibility, read through the export's own context
        var ordered = criteria.Order(InTab(criteria.Filter(source), q.Tab), reader.Database);
        var rows = ListSnapshot.ReadAsync(reader.Database, ordered.AsAsyncEnumerable, ct);
        await foreach (var row in ListPages.DescribeAsync<Invoice, InvoiceRow>(rows, (page, c) => DescribeAsync(page, amounts, attorneys: true, c), cancellationToken: ct))
        {
            yield return row;
        }
    }

    /// <summary>
    /// A page's rows with their Client, arrangement, office and (with <paramref name="attorneys"/>) billing attorney's name: one call or
    /// query each per page.
    /// </summary>
    private async Task<IReadOnlyList<InvoiceRow>> DescribeAsync(IReadOnlyList<Invoice> page, bool amounts, bool attorneys, CancellationToken ct)
    {
        if (page.Count == 0)
        {
            return [];
        }

        var clientNames = await clients.GetAsync(page.Select(i => i.ClientId).Distinct().ToList(), ct);
        var arrangementIds = page.Select(i => i.ArrangementId).Distinct().ToList();
        var arrangements = await db.Arrangements.AsNoTracking().IgnoreAutoIncludes().Where(a => arrangementIds.Contains(a.Id))
            .Select(a => new ArrangementRef(a.Id, a.Code, a.Name, a.Active)).ToDictionaryAsync(a => a.Id, ct);
        var offices = await referenceLists.GetAsync(ReferenceList.Office, page.Select(i => i.OfficeId).Distinct().ToList(), ct);
        var attorneyIds = attorneys ? page.Where(i => i.BillingAttorneyId is not null).Select(i => i.BillingAttorneyId!.Value).Distinct().ToList() : [];
        var names = attorneyIds.Count == 0 ? new Dictionary<Guid, ProfessionalSummary>()
            : await professionals.GetAsync(attorneyIds, page.Max(i => i.IssueDate), ct);
        return page.Select(i => new InvoiceRow(
            i.Id, i.Number, i.Prefix, i.SeriesId, i.SeriesKind, i.State, i.OfficeId, offices.GetValueOrDefault(i.OfficeId)?.Name,
            clientNames.GetValueOrDefault(i.ClientId) is { } cl ? new PrebillClient(cl.Id, cl.Code, cl.Name) : new PrebillClient(i.ClientId, "", ""),
            arrangements.GetValueOrDefault(i.ArrangementId), i.PayorName, i.PayorPosition, i.BillingAttorneyId,
            i.BillingAttorneyId is { } b ? names.GetValueOrDefault(b)?.Name : null, i.IssueDate, i.DueDate, i.Currency,
            amounts ? i.Gross : null, amounts ? i.Discounts : null, amounts ? i.Net : null, i.PayorCurrency, amounts ? i.NetPayorCurrency : null,
            i.PrebillId, i.PrebillNumber, i.Version)).ToList();
    }

    /// <summary>
    /// The Invoice page's header (§3.4.5): ≤ 6 queries. The Invoice it replaces and the one replacing it, and its Pre-bill's state and
    /// item-status progress (what the page's actions need, §3.7.5), come in the header's own query by key and by the <c>replaces_id</c> index.
    /// </summary>
    public async Task<InvoiceView?> GetAsync(Guid id, Actor actor, CancellationToken ct)
    {
        var header = await (await VisibleAsync(actor, ct)).Where(i => i.Id == id).Select(i => new
        {
            Invoice = i,
            Replaces = db.Invoices.Where(r => r.Id == i.ReplacesId).Select(r => new InvoiceLink(r.Id, r.Prefix, r.Number)).FirstOrDefault(),
            ReplacedBy = db.Invoices.Where(r => r.ReplacesId == i.Id).OrderByDescending(r => r.CreatedAt).Select(r => new InvoiceLink(r.Id, r.Prefix, r.Number)).FirstOrDefault(),
            Prebill = db.Prebills.Where(p => p.Id == i.PrebillId).Select(p => new { p.State, p.ItemStatusGeneration, p.ItemStatusDone, p.Version }).FirstOrDefault(),
            // What a cancel acts on and sends back (§3.7.5): the Pre-bill's issued Invoices, one per Payor (≤ 500).
            Live = db.Invoices.Where(r => r.PrebillId == i.PrebillId && r.State == InvoiceState.Issued).OrderBy(r => r.Number).Take(500)
                .Select(r => new InvoiceLink(r.Id, r.Prefix, r.Number)).ToList(),
        }).FirstOrDefaultAsync(ct);
        if (header is null)
        {
            return null;
        }

        var invoice = header.Invoice;

        var amounts = actor.Can(PrebillService.ViewAmounts);
        var row = (await DescribeAsync([invoice], amounts, attorneys: true, ct))[0];
        var rates = await db.IssuanceExchangeRates.AsNoTracking().Where(r => r.IssuanceId == invoice.IssuanceId).OrderBy(r => r.FromCurrency)
            .Select(r => new IssuanceRateView(r.FromCurrency, r.ToCurrency, amounts ? r.Rate : null, r.RateDate, r.Source, r.Bulletin, r.Updated)).ToListAsync(ct);
        var matterCount = await db.IssuanceAmounts.AsNoTracking()
            .Where(a => a.IssuanceId == invoice.IssuanceId && a.PayorPosition == invoice.PayorPosition).Select(a => a.MatterPosition).Distinct().CountAsync(ct);
        return new InvoiceView(row, invoice.PayorId, invoice.PersonId, amounts ? invoice.PayorRate : null, Addressee(invoice.Addressee), invoice.CanceledBy,
            invoice.CanceledAt, invoice.CancelReason, rates, matterCount, invoice.CreatedBy, invoice.CreatedAt)
        {
            CancelWay = invoice.CancelWay,
            Replaces = header.Replaces,
            ReplacedBy = header.ReplacedBy,
            PrebillState = header.Prebill?.State,
            PrebillVersion = header.Prebill?.Version,
            ItemsMarking = header.Prebill is { } p && p.ItemStatusDone < p.ItemStatusGeneration,
            PrebillInvoices = header.Live,
        };
    }

    /// <summary>The Invoice's Matters with this Payor's amounts and discount lines (the Issuance), 50 rows a page by (Matter position, kind).</summary>
    public async Task<InvoiceMatterPage?> MattersAsync(Guid id, string? after, Actor actor, CancellationToken ct)
    {
        var invoice = await (await VisibleAsync(actor, ct)).Where(i => i.Id == id).Select(i => new { i.IssuanceId, i.PayorPosition }).FirstOrDefaultAsync(ct);
        if (invoice is null)
        {
            return null;
        }

        const int pageSize = 50;
        var query = db.IssuanceAmounts.AsNoTracking().Where(a => a.IssuanceId == invoice.IssuanceId && a.PayorPosition == invoice.PayorPosition);
        if (MatterCursor.Parse(after) is { } c)
        {
            query = query.Where(a => a.MatterPosition > c.Position || (a.MatterPosition == c.Position && string.Compare(a.ItemKind, c.Kind) > 0));
        }

        var rows = await query.OrderBy(a => a.MatterPosition).ThenBy(a => a.ItemKind).Take(pageSize + 1).ToListAsync(ct);
        var page = rows.Take(pageSize).ToList();
        var positions = page.Select(r => r.MatterPosition).Distinct().ToList();
        var lines = await db.IssuanceDiscounts.AsNoTracking()
            .Where(d => d.IssuanceId == invoice.IssuanceId && d.PayorPosition == invoice.PayorPosition && positions.Contains(d.MatterPosition))
            .OrderBy(d => d.MatterPosition).ThenBy(d => d.Position).ToListAsync(ct);
        var names = await matters.GetAsync(page.Select(r => r.MatterId).Distinct().ToList(), ct);
        var amounts = actor.Can(PrebillService.ViewAmounts);
        var byMatter = lines.ToLookup(l => l.MatterPosition);
        var items = page.Select(r => new DraftMatterRow(r.MatterId, r.MatterPosition, names.GetValueOrDefault(r.MatterId)?.Code, names.GetValueOrDefault(r.MatterId)?.Title,
            r.ItemKind, amounts ? r.Gross : null, amounts ? r.Discounts : null, amounts ? r.Net : null,
            byMatter[r.MatterPosition].Select(l => new DraftDiscountRow(l.Label, l.Source, l.Percent, amounts ? l.Amount : null)).ToList())).ToList();
        return new InvoiceMatterPage(items, rows.Count > pageSize ? MatterCursor.Format(page[^1].MatterPosition, page[^1].ItemKind) : null);
    }

    /// <summary>The Invoice's history (§3.16), newest first, 50 a page by keyset.</summary>
    public async Task<DraftEventPage?> EventsAsync(Guid id, Guid? before, Actor actor, CancellationToken ct)
    {
        if (!await (await VisibleAsync(actor, ct)).AnyAsync(i => i.Id == id, ct))
        {
            return null;
        }

        const int pageSize = 50;
        var query = db.InvoiceEvents.AsNoTracking().Where(e => e.DocumentId == id);
        if (before is { } b && await db.InvoiceEvents.AsNoTracking().Where(e => e.Id == b).Select(e => (DateTimeOffset?)e.At).FirstOrDefaultAsync(ct) is { } at)
        {
            query = query.Where(e => e.At < at || (e.At == at && e.Id.CompareTo(b) < 0));
        }

        var rows = await query.OrderByDescending(e => e.At).ThenByDescending(e => e.Id).Take(pageSize + 1)
            .Select(e => new DraftEventRow(e.Id, e.Kind, e.At, e.By, e.Reason, e.Detail)).ToListAsync(ct);
        return new DraftEventPage(rows.Take(pageSize).ToList(), rows.Count > pageSize ? rows[pageSize - 1].Id : null);
    }

    private static JsonNode? Addressee(string json)
    {
        try
        {
            return JsonNode.Parse(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record MatterCursor(int Position, string Kind)
    {
        public static MatterCursor? Parse(string? text) =>
            text?.Split('|', 2) is [var p, var k] && int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out var position) ? new(position, k) : null;

        public static string Format(int position, string kind) => $"{position.ToString(CultureInfo.InvariantCulture)}|{kind}";
    }
}

public sealed record InvoiceQuery(string? Tab, string? After, int PageSize);

/// <summary>
/// The tabs' counts. <see cref="AtLeast"/>: the filter holds more than <see cref="InvoiceLimits.CountMaxRows"/> Invoices, so each count
/// is what a bounded read found (a lower bound, shown "50.000+") and the totals are not summed.
/// </summary>
public sealed record InvoiceCounts(int Issued, int Canceled, int All)
{
    public bool AtLeast { get; init; }
}

/// <summary>
/// The bounds of the Faturas list and the bulk issue by filter (§3.4.5, §4): a singleton, never changed in production; tests lower
/// them to reach each bound with a few rows.
/// </summary>
public sealed class InvoiceLimits
{
    /// <summary>The first page's counts read at most this many Invoices + 1; the totals are summed only below it.</summary>
    public int CountMaxRows { get; set; } = 50_000;

    /// <summary>The most Pre-bills one bulk issue by filter takes: ten requests of <see cref="IssueRequest.MaxPrebills"/>.</summary>
    public int BulkIssueMax { get; set; } = 5_000;

    /// <summary>The Pre-bills of one request of a bulk issue by filter (one job each).</summary>
    public int BulkIssueChunk { get; set; } = IssueRequest.MaxPrebills;
}

/// <summary>A tab's totals in one currency (the list's totals tabs): its Invoices and their amounts (null without <c>billing.view-amounts</c>).</summary>
public sealed record InvoiceTotal(string Currency, int Count, decimal? Gross, decimal? Discounts, decimal? Net);

/// <param name="TotalsCapped">The filter holds more than <see cref="InvoiceLimits.CountMaxRows"/> Invoices: no totals until a filter narrows it.</param>
public sealed record InvoicePage(
    IReadOnlyList<InvoiceRow> Items, string? Next, int PageSize, InvoiceCounts? Counts, IReadOnlyList<InvoiceTotal>? Totals, bool TotalsCapped);

public sealed record InvoiceRow(
    Guid Id, long Number, string? Prefix, Guid SeriesId, SeriesKind SeriesKind, InvoiceState State, Guid OfficeId, string? OfficeName, PrebillClient Client,
    ArrangementRef? Arrangement, string? PayorName, int PayorPosition, Guid? BillingAttorneyId, string? BillingAttorneyName, DateOnly IssueDate, DateOnly DueDate,
    string Currency, decimal? Gross, decimal? Discounts, decimal? Net, string? PayorCurrency, decimal? NetPayorCurrency, Guid PrebillId, long PrebillNumber, int Version);

public sealed record InvoiceView(
    InvoiceRow Invoice, Guid PayorId, Guid PersonId, decimal? PayorRate, JsonNode? Addressee, string? CanceledBy, DateTimeOffset? CanceledAt, string? CancelReason,
    IReadOnlyList<IssuanceRateView> Rates, int Matters, string CreatedBy, DateTimeOffset CreatedAt)
{
    /// <summary>How it was cancelled (<c>Reissued</c>, <c>Corrected</c>, <c>Released</c>); null while <i>Emitida</i> (§3.7.5).</summary>
    public InvoiceCancelWay? CancelWay { get; init; }

    /// <summary><i>Substitui a fatura</i>: the Invoice this one replaces.</summary>
    public InvoiceLink? Replaces { get; init; }

    /// <summary><i>Substituída por</i>: the Invoice that replaces this one.</summary>
    public InvoiceLink? ReplacedBy { get; init; }

    /// <summary>Its Pre-bill's state: the cancels apply to a <i>Faturada</i> one only.</summary>
    public PrebillState? PrebillState { get; init; }

    /// <summary>Its Pre-bill's version, sent with a cancel.</summary>
    public int? PrebillVersion { get; init; }

    /// <summary>Its Pre-bill's entries are still being updated by the last act (§3.4.1): every act waits (<c>items-still-marking</c>).</summary>
    public bool ItemsMarking { get; init; }

    /// <summary>Its Pre-bill's issued Invoices: what a cancel cancels, named in its dialog and sent back with it.</summary>
    public IReadOnlyList<InvoiceLink> PrebillInvoices { get; init; } = [];
}

/// <summary>Another Invoice named on an Invoice's page.</summary>
public sealed record InvoiceLink(Guid Id, string? Prefix, long Number);

public sealed record InvoiceMatterPage(IReadOnlyList<DraftMatterRow> Items, string? Next);
