using System.Linq.Expressions;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Legal.Application;

/// <summary>
/// Matters (docs/specs/clients-and-matters.md, ADR-0024). A new Matter gets its own Billing Arrangement, which holds its Payors
/// (ADR-0045 §2, §4), through <see cref="IMatterBillingSetup"/>.
/// </summary>
internal sealed partial class MatterService(
    LegalDbContext db, IRecordValidator records, LegalClock clock, IDataIssues dataIssues, IEnumerable<IMatterBillingSetup> billing,
    Microsoft.Extensions.Logging.ILogger<MatterService> logger, RecordReferences references, IProfessionalDirectory professionals,
    MatterNumbering numbering, ITenantSettings settings, IBillingCoverage coverage, MatterRouteNotifier routes)
{
    /// <summary>The fields the Matters list may be sorted and filtered by (docs/ux/list-parity.md).</summary>
    public static readonly ListFields<Matter> Fields = new ListFields<Matter>()
        .Code("code", m => m.Code)
        .Code("number", m => m.Number)
        .Text("title", m => m.Title, key: m => m.TitleSearch)
        .Code("clientCode", m => m.Client.Code)
        .Text("clientName", m => m.Client.Person.Name, key: m => m.Client.Person.NameSearch)
        .Reference("clientId", m => m.ClientId)
        .Enum("status", m => m.Status)
        .Boolean("active", m => m.Active)
        .Boolean("timeEntriesBlocked", m => m.TimeEntriesBlocked)
        .Boolean("expensesBlocked", m => m.ExpensesBlocked)
        .Boolean("confidential", m => m.Confidential)
        .Date("openedOn", m => m.OpenedOn)
        .Date("closedOn", m => m.ClosedOn)
        .Number("openIssues", m => m.OpenDataIssues)
        // Professionals filter only: no sort by a Professional's name (ADR-0051 §5). Reference Lists sort by the entry's name.
        .Reference("responsiblePartnerId", m => m.ResponsiblePartnerId)
        .Reference("requestingProfessionalId", m => m.RequestingProfessionalId)
        .Reference("originatingProfessionalId", m => m.OriginatingProfessionalId)
        .Reference("reviewerProfessionalId", m => m.ReviewerProfessionalId)
        .Reference("officeId", m => m.OfficeId, sortKey: m => m.Office!.NameSearch)
        .Reference("practiceAreaId", m => m.PracticeAreaId, sortKey: m => m.PracticeArea!.NameSearch)
        .Reference("practiceSubareaId", m => m.PracticeSubareaId, sortKey: m => m.PracticeSubarea!.NameSearch)
        // The Parent Matter ("Caso principal"): a child is billed by its parent's arrangements (billing-arrangements §2 rule 16).
        .Reference("parentMatterId", m => m.ParentMatterId, sortKey: m => m.ParentMatter!.CodeKey)
        .ThenBy(m => m.Id)
        .SortByDefault("clientName,clientCode,number");

    /// <param name="arrangements">Each row with the Billing Arrangements that bill it this month (<c>billing-arrangements.view</c>).</param>
    public async Task<MatterPage> ListAsync(MatterQuery q, ListCriteria<Matter> criteria, CancellationToken ct, bool arrangements = false)
    {
        var pageSize = Math.Clamp(q.PageSize, 1, 100);
        // A search of common words only (a surname) is bounded to a seed set and marked partial (docs/specs/matter-search.md).
        var (query, partial, _) = await FilteredAsync(q, criteria, exact: false, ct);

        // Counts per status for the status tabs, with every other filter applied (docs/ux/reference-patterns.md); only when asked
        // (the first page): the next pages keep the first page's, so a page costs no full pass of the filtered set (ADR-0048).
        var counts = q.Count
            ? await query.GroupBy(m => m.Status).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct)
            : null;
        if (q.Status is { } status)
        {
            query = query.Where(m => m.Status == status);
        }

        int? total = q.Count ? await query.CountAsync(ct) : null;

        // Keyset pages in the order asked for, never OFFSET (ADR-0048): the rows after the previous page's last one.
        var keyset = await criteria.PageAsync(query, db.Database, ToListItem, q.After, pageSize, ct);
        var items = keyset.Items;
        // The Professionals' names, one directory call per page (ADR-0051 §5).
        var people = await professionals.GetAsync(items.SelectMany(i => i.ProfessionalIds).ToList(), clock.Today, ct);
        items = items.Select(i => i.WithNames(people)).ToList();
        if (arrangements)
        {
            items = await WithArrangementsAsync(items, ct); // one batch call per page (billing-arrangements.md §7.1)
        }

        return new MatterPage(items, total, keyset.Next, pageSize, counts is null ? null : StatusCounts.From(counts), partial);
    }

    /// <summary>Every Matter the list shows with these filters, in its order, as a CSV export.</summary>
    /// <param name="arrangements">With the Billing Arrangements' columns (<c>billing-arrangements.view</c>), read per batch of 500 rows.</param>
    public async Task<ListExport> ExportAsync(MatterQuery q, ListCriteria<Matter> criteria, CancellationToken ct, bool arrangements = false)
    {
        // Every match, never a partial seed: the file is the whole list.
        var (query, _, broad) = await FilteredAsync(q, criteria, exact: true, ct);
        if (q.Status is { } status)
        {
            query = query.Where(m => m.Status == status);
        }

        // The Professionals of the whole export in one query (the four columns' union, distinct: at most one row per
        // Professional), then one directory call (Spec §4), read when the file is written (in the worker for a large one).
        IReadOnlyDictionary<Guid, ProfessionalSummary> people = new Dictionary<Guid, ProfessionalSummary>();
        async Task LoadPeopleAsync(CancellationToken token)
        {
            var ids = await query.Select(m => m.ResponsiblePartnerId)
                .Concat(query.Select(m => m.RequestingProfessionalId))
                .Concat(query.Select(m => m.OriginatingProfessionalId))
                .Concat(query.Select(m => m.ReviewerProfessionalId))
                .Where(id => id != null).Distinct().Select(id => id!.Value).ToListAsync(token);
            people = await professionals.GetAsync(ids, clock.Today, token);
        }

        string? Initials(Guid? id) => ProfessionalRef.Of(id, people)?.Initials;
        string? Name(Guid? id) => ProfessionalRef.Of(id, people)?.Name;
        List<(string, Func<MatterListItem, object?>)> columns = [
            ("code", r => r.Code), ("client_code", r => r.ClientCode), ("client_name", r => r.ClientName), ("number", r => r.Number), ("title", r => r.Title),
            ("status", r => r.Status), ("active", r => r.Active), ("time_entries_blocked", r => r.TimeEntriesBlocked),
            ("expenses_blocked", r => r.ExpensesBlocked), ("opened_on", r => r.OpenedOn), ("open_issues", r => r.OpenIssues),
            ("responsible_partner_initials", r => Initials(r.Ids.Responsible)), ("responsible_partner", r => Name(r.Ids.Responsible)),
            ("requesting_professional_initials", r => Initials(r.Ids.Requesting)), ("requesting_professional", r => Name(r.Ids.Requesting)),
            ("originating_professional_initials", r => Initials(r.Ids.Originating)), ("originating_professional", r => Name(r.Ids.Originating)),
            ("reviewer_initials", r => Initials(r.Ids.Reviewer)), ("reviewer", r => Name(r.Ids.Reviewer)),
            ("office_code", r => r.Office?.Code), ("office", r => r.Office?.Name),
            ("practice_area_code", r => r.PracticeArea?.Code), ("practice_area", r => r.PracticeArea?.Name),
            ("practice_subarea_code", r => r.PracticeSubarea?.Code), ("practice_subarea", r => r.PracticeSubarea?.Name),
            ("other_reviewers", r => string.Join("; ", (r.OtherReviewers ?? []).Select(p => p.Name))),
            ("parent_matter_code", r => r.ParentMatter?.Code), ("parent_matter", r => r.ParentMatter?.Title)];
        if (arrangements)
        {
            columns.AddRange([
                ("billing_arrangement_codes", r => string.Join("; ", (r.BillingArrangements ?? []).Select(a => a.Code))),
                ("billing_arrangements", r => ArrangementsText(r.BillingArrangements))]);
        }

        IAsyncEnumerable<MatterListItem> Rows() => ListSnapshot.ReadAsync(db.Database, () => criteria.Order(query, db.Database).Select(ToListItem).AsAsyncEnumerable(), ct);
        async IAsyncEnumerable<MatterListItem> Written()
        {
            await LoadPeopleAsync(ct);
            await foreach (var row in InBatchesAsync(Rows(), arrangements, ct))
            {
                yield return row;
            }
        }

        // A search with a common word probes Matters one by one: nothing is counted in the request (only whether one row matches);
        // the worker counts and writes the file (ADR-0048).
        return broad
            ? ListExport.Of(await query.Select(m => m.Id).Take(1).CountAsync(ct), Written, columns) with { Background = true, CountLater = token => query.CountAsync(token) }
            : ListExport.Of(await query.CountAsync(ct), Written, columns);
    }

    /// <summary>
    /// The condition the Matters list's advanced filter sends for "any reviewer" (time-review-by-matter.md §3.1): the
    /// Professional is the Responsible Partner, the Matter Reviewer or one of the Other Reviewers. Not a <see cref="Fields"/>
    /// entry (three columns and a child table); <c>in</c> and <c>notIn</c>, never a sort.
    /// </summary>
    public const string ReviewerFilterField = "reviewerAny";

    /// <summary>Takes the <c>reviewerAny:in|notIn:ids</c> conditions out of the list's <c>f</c> parameters; the rest go to <see cref="Fields"/>.</summary>
    public static (string[]? Others, IReadOnlyList<MatterIdFilter> Filters, IReadOnlyList<ListProblem> Problems) ReviewerFilters(string[]? filters)
    {
        var prefix = ReviewerFilterField + ":";
        var mine = filters?.Where(f => f.StartsWith(prefix, StringComparison.Ordinal)).ToList() ?? [];
        if (mine.Count == 0)
        {
            return (filters, [], []);
        }

        var result = new List<MatterIdFilter>();
        foreach (var condition in mine)
        {
            var parts = condition.Split(':', 3);
            var ids = parts.Length == 3
                ? parts[2].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(v => Guid.TryParse(v, out var g) ? g : (Guid?)null).ToList()
                : [];
            if (parts.Length != 3 || parts[1] is not ("in" or "notIn") || ids.Count == 0 || ids.Count > ListFields<Matter>.MaxValues || ids.Any(g => g is null))
            {
                return (filters, [], [new("f", "invalid-filter", $"'{condition}' is not a valid filter: use {ReviewerFilterField}:in:<ids> or notIn (at most {ListFields<Matter>.MaxValues}).")]);
            }

            result.Add(new MatterIdFilter(ids.Select(g => g!.Value).ToList(), Exclude: parts[1] == "notIn"));
        }

        return (filters!.Where(f => !f.StartsWith(prefix, StringComparison.Ordinal)).ToArray(), result, []);
    }

    /// <summary>The most Matters the arrangement filter may name (billing-arrangements.md §7.1); more is refused, not sent as one statement.</summary>
    public const int ArrangementFilterLimit = 20_000;

    /// <summary>The condition the Matters list's advanced filter sends for Billing Arrangements; not a <see cref="Fields"/> entry (another module's data).</summary>
    public const string ArrangementFilterField = "billingArrangementId";

    /// <summary>
    /// Takes the Billing Arrangement conditions (<c>billingArrangementId:in|notIn:ids</c>) out of the list's <c>f</c> parameters and
    /// turns each into the Matters the arrangements bill this month; the other conditions are returned for <see cref="Fields"/>.
    /// Refused without <paramref name="permitted"/> (<c>billing-arrangements.view</c>) or when the arrangements bill too many Matters.
    /// </summary>
    public async Task<(string[]? Others, IReadOnlyList<MatterIdFilter> Filters, IReadOnlyList<ListProblem> Problems)> ArrangementFiltersAsync(
        string[]? filters, bool permitted, CancellationToken ct)
    {
        var prefix = ArrangementFilterField + ":";
        var mine = filters?.Where(f => f.StartsWith(prefix, StringComparison.Ordinal)).ToList() ?? [];
        if (mine.Count == 0)
        {
            return (filters, [], []);
        }

        var rest = filters!.Where(f => !f.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
        if (!permitted)
        {
            return (rest, [], [new("f", "field-not-permitted", "Your profile can't see billing arrangements (billing-arrangements.view).")]);
        }

        var result = new List<MatterIdFilter>();
        foreach (var condition in mine)
        {
            var parts = condition.Split(':', 3);
            var ids = parts.Length == 3
                ? parts[2].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(v => Guid.TryParse(v, out var g) ? g : (Guid?)null).ToList()
                : [];
            if (parts.Length != 3 || parts[1] is not ("in" or "notIn") || ids.Count == 0 || ids.Any(g => g is null))
            {
                return (rest, [], [new("f", "invalid-filter", $"'{condition}' is not a valid filter: use {ArrangementFilterField}:in:<ids> or notIn.")]);
            }

            var matters = await coverage.MattersCoveredByAsync(ids.Select(g => g!.Value).ToList(), clock.Today, ArrangementFilterLimit, ct);
            if (matters.Count > ArrangementFilterLimit)
            {
                return (rest, [], [new("f", "billing-arrangement-filter-too-broad",
                    $"These billing arrangements bill more than {ArrangementFilterLimit} matters: filter by client or another field instead.")]);
            }

            result.Add(new MatterIdFilter(matters, Exclude: parts[1] == "notIn"));
        }

        return (rest, result, []);
    }

    /// <summary>"Name" when one arrangement bills every kind; "Name (Fees); Other (Expenses)" when they differ.</summary>
    private static string ArrangementsText(IReadOnlyList<MatterArrangement>? arrangements) => arrangements is null or [] ? ""
        : arrangements.Count == 1 ? arrangements[0].Name
        : string.Join("; ", arrangements.Select(a => $"{a.Name} ({string.Join(", ", a.Kinds)})"));

    private async Task<List<MatterListItem>> WithArrangementsAsync(IReadOnlyList<MatterListItem> items, CancellationToken ct)
    {
        var covered = await coverage.ArrangementsOfMattersAsync(items.Select(i => i.Id).ToList(), clock.Today, ct);
        return items.Select(i => i with { BillingArrangements = covered.GetValueOrDefault(i.Id) ?? [] }).ToList();
    }

    /// <summary>
    /// The export's rows with their Other Reviewers (one query and one directory call per batch) and, with
    /// <paramref name="arrangements"/>, their arrangements (one coverage query), read per batch of 500 so memory stays one batch.
    /// </summary>
    private async IAsyncEnumerable<MatterListItem> InBatchesAsync(
        IAsyncEnumerable<MatterListItem> rows, bool arrangements, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        var batch = new List<MatterListItem>(500);
        async Task<List<MatterListItem>> CompleteAsync()
        {
            var items = await WithOtherReviewersAsync(batch, ct);
            return arrangements ? await WithArrangementsAsync(items, ct) : items;
        }

        await foreach (var row in rows.WithCancellation(ct))
        {
            batch.Add(row);
            if (batch.Count == 500)
            {
                foreach (var item in await CompleteAsync())
                {
                    yield return item;
                }

                batch.Clear();
            }
        }

        foreach (var item in await CompleteAsync())
        {
            yield return item;
        }
    }

    /// <summary>The rows with their Other Reviewers' names: one query on <c>matter_reviewer</c> and one directory call (ADR-0051 §5).</summary>
    private async Task<List<MatterListItem>> WithOtherReviewersAsync(IReadOnlyList<MatterListItem> items, CancellationToken ct)
    {
        if (items.Count == 0)
        {
            return [];
        }

        var ids = items.Select(i => i.Id).ToList();
        var rows = await db.MatterReviewers.AsNoTracking().Where(r => ids.Contains(r.MatterId))
            .OrderBy(r => r.MatterId).ThenBy(r => r.Position).ThenBy(r => r.ProfessionalId)
            .Select(r => new { r.MatterId, r.ProfessionalId }).ToListAsync(ct);
        var people = await professionals.GetAsync(rows.Select(r => r.ProfessionalId).Distinct().ToList(), clock.Today, ct);
        var byMatter = rows.ToLookup(r => r.MatterId, r => r.ProfessionalId);
        return items.Select(i => i with { OtherReviewers = OtherReviewerRefs(byMatter[i.Id], people) }).ToList();
    }

    /// <summary>The Other Reviewers' names, in their stored order (the order a Pre-bill's reviewer flow follows).</summary>
    private static List<ProfessionalRef> OtherReviewerRefs(IEnumerable<Guid> ids, IReadOnlyDictionary<Guid, ProfessionalSummary> people) =>
        ids.Select(id => ProfessionalRef.Of(id, people)).OfType<ProfessionalRef>().ToList();

    private static readonly Expression<Func<Matter, MatterListItem>> ToListItem = m => new MatterListItem(
        m.Id, m.Code, m.Number, m.Title, m.ClientId, m.Client.Code, m.Client.Person.Name, m.Status, m.Active,
        m.TimeEntriesBlocked, m.ExpensesBlocked, m.OpenedOn, m.OpenDataIssues,
        new MatterProfessionalIds(m.ResponsiblePartnerId, m.RequestingProfessionalId, m.OriginatingProfessionalId, m.ReviewerProfessionalId),
        null, null, null, null,
        m.Office == null ? null : new EntryRef(m.Office.Id, m.Office.Code, m.Office.Name, m.Office.NameEn, m.Office.NameEs),
        m.PracticeArea == null ? null : new EntryRef(m.PracticeArea.Id, m.PracticeArea.Code, m.PracticeArea.Name, m.PracticeArea.NameEn, m.PracticeArea.NameEs),
        m.PracticeSubarea == null ? null : new EntryRef(m.PracticeSubarea.Id, m.PracticeSubarea.Code, m.PracticeSubarea.Name, m.PracticeSubarea.NameEn, m.PracticeSubarea.NameEs),
        null, null, m.ParentMatter == null ? null : new ParentMatterRef(m.ParentMatter.Id, m.ParentMatter.Code, m.ParentMatter.Title));

    /// <summary>The list's filters, except the status (the status tabs count across it).</summary>
    /// <param name="exact">Every match (the export) rather than the list's bounded set for a search of common words only.</param>
    private async Task<(IQueryable<Matter> Query, bool Partial, bool Broad)> FilteredAsync(MatterQuery q, ListCriteria<Matter> criteria, bool exact, CancellationToken ct)
    {
        var query = db.Matters.AsNoTracking().AsQueryable();
        if (q.ClientId is { } clientId)
        {
            query = query.Where(m => m.ClientId == clientId);
        }
        if (q.Active is { } active)
        {
            query = query.Where(m => m.Active == active);
        }
        if (q.Blocked is { } blocked)
        {
            query = query.Where(m => (m.TimeEntriesBlocked || m.ExpensesBlocked) == blocked);
        }
        if (q.Confidential is { } confidential)
        {
            query = query.Where(m => m.Confidential == confidential);
        }
        if (q.WithIssues is { } withIssues)
        {
            query = query.Where(m => (m.OpenDataIssues > 0) == withIssues); // Data Issues, ADR-0028
        }
        foreach (var filter in q.MatterIds ?? [])
        {
            query = query.WhereIdIn(filter.Ids, filter.Exclude); // the Billing Arrangement filter (billing-arrangements.md §7.1)
        }
        foreach (var filter in q.Reviewers ?? [])
        {
            // reviewerAny (time-review-by-matter.md §3.1): ≤ 50 ids; the professional_id indexes of matter and matter_reviewer.
            var ids = filter.Ids.Select(id => (Guid?)id).ToList();
            var plain = filter.Ids.ToList();
            query = filter.Exclude
                ? query.Where(m => !(ids.Contains(m.ResponsiblePartnerId) || ids.Contains(m.ReviewerProfessionalId)
                    || db.MatterReviewers.Any(r => r.MatterId == m.Id && plain.Contains(r.ProfessionalId))))
                : query.Where(m => ids.Contains(m.ResponsiblePartnerId) || ids.Contains(m.ReviewerProfessionalId)
                    || db.MatterReviewers.Any(r => r.MatterId == m.Id && plain.Contains(r.ProfessionalId)));
        }
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            // The picker's matching (Matter Code, client code, CNPJ/CPF, words), index-backed (docs/specs/matter-search.md).
            var filter = await MatterSearchService.WhereMatchesAsync(db, query, q.Search, q.FullTaxIds, exact, ct);
            return (criteria.Filter(filter.Query), filter.Partial, filter.Broad);
        }

        return (criteria.Filter(query), false, false);
    }

    public async Task<Matter?> GetAsync(Guid id, CancellationToken ct) =>
        await db.Matters.AsNoTracking().Include(m => m.Client).ThenInclude(c => c.Person).Include(m => m.OtherReviewers).AsSplitQuery()
            .FirstOrDefaultAsync(m => m.Id == id, ct);

    /// <summary>The Professionals and Reference List entries a Matter shows (docs/specs/pilot-fields.md §2).</summary>
    public async Task<MatterReferenceViews> ReferencesAsync(Matter m, CancellationToken ct)
    {
        var people = await professionals.GetAsync(
            new[] { m.ResponsiblePartnerId, m.RequestingProfessionalId, m.OriginatingProfessionalId, m.ReviewerProfessionalId }.OfType<Guid>()
                .Concat(m.OtherReviewerIdsInOrder()).ToList(), clock.Today, ct);
        async Task<EntryRef?> Entry(ReferenceList list, Guid? id) => id is { } i
            ? await ReferenceListDirectory.Entries(db, list).Where(e => e.Id == i).Select(e => new EntryRef(e.Id, e.Code, e.Name, e.NameEn, e.NameEs)).FirstOrDefaultAsync(ct)
            : null;
        return new MatterReferenceViews(
            ProfessionalRef.Of(m.ResponsiblePartnerId, people), ProfessionalRef.Of(m.RequestingProfessionalId, people),
            ProfessionalRef.Of(m.OriginatingProfessionalId, people), ProfessionalRef.Of(m.ReviewerProfessionalId, people),
            await Entry(ReferenceList.Office, m.OfficeId), await Entry(ReferenceList.PracticeArea, m.PracticeAreaId),
            await Entry(ReferenceList.PracticeSubarea, m.PracticeSubareaId),
            OtherReviewerRefs(m.OtherReviewerIdsInOrder(), people));
    }

    public async Task<Outcome<Matter>> CreateAsync(Guid clientId, MatterData data, Actor actor, CancellationToken ct, string? typedNumber = null)
    {
        var client = await db.Clients.Include(c => c.Person).ThenInclude(p => p.Addresses).AsSplitQuery().FirstOrDefaultAsync(c => c.Id == clientId, ct);
        if (client is null)
        {
            return Outcome<Matter>.Invalid("clientId", "not-found", "This Client does not exist.");
        }

        if (client.Status == OpenStatus.Closed)
        {
            return Outcome<Matter>.Invalid("clientId", "client-closed", "The Client is closed; reopen it before adding Matters.");
        }

        if (!client.AcceptsNewMatters)
        {
            return Outcome<Matter>.Invalid("clientId", "client-refuses-new-matters", "The Client does not accept new Matters.");
        }

        var problems = await ValidateAsync(client, matterId: null, data, OpenStatus.Open, closedOn: null, number: "", actor, ct);
        problems.AddRange(await CheckReferencesAsync(data, saved: null, ct));
        problems.AddRange(await CheckOtherReviewersAsync(data, new HashSet<Guid>(), ct));
        if (problems.Count > 0)
        {
            return Outcome<Matter>.Invalid(problems);
        }

        // The number and code under the counter's row lock, held until the Matter is saved (ADR-0049 §2).
        var policy = await NumberingPolicy.ReadAsync(settings, ct);
        Matter matter;
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            var (number, problem) = await numbering.MatterNumberAsync(client, typedNumber, policy, ct);
            if (problem is not null)
            {
                return Outcome<Matter>.Invalid(problem.Path, problem.Code, problem.Message);
            }

            matter = Matter.Create(client, number!, policy.Format, data, actor.Login, clock.Now);
            db.Matters.Add(matter);
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException e) when (LegalDesk.Platform.Tenancy.Contracts.DbErrors.UniqueIndexOf(e) is { } index
                && (index.Contains("CODE_KEY", StringComparison.Ordinal) || index.Contains("MATTER_NUMBER", StringComparison.Ordinal)))
            {
                // The counter lock serialises numbering; these are the unique indexes' last guard (a Matter saved outside it).
                return index.Contains("CODE_KEY", StringComparison.Ordinal)
                    ? Outcome<Matter>.Invalid("number", "code-taken", "Another Matter took this code a moment ago.")
                    : Outcome<Matter>.Invalid("number", "number-taken", "Another Matter took this number a moment ago.");
            }

            await transaction.CommitAsync(ct);
        }

        await routes.NotifyAsync([matter.Id], ct); // the Matter review route (ADR-0053 §3)

        // Its own Billing Arrangement: the Client's Person pays 100%, at its main address (ADR-0045 §2).
        var created = new NewMatter(matter.Id, matter.Number, matter.Title, matter.OpenedOn, client.Id, client.PersonId,
            client.Person.Addresses.FirstOrDefault(a => a.Main)?.Id, matter.ParentMatterId, matter.OfficeId);
        foreach (var setup in billing)
        {
            try
            {
                await setup.OnMatterCreatedAsync(created, actor.Login, ct);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // The Matter is saved; its arrangement is made again on the next read of its Billing card or by the nightly
                // Coverage Check (ADR-0045 §2), so the User's work is never lost to a failure here.
                LogBillingSetupFailed(logger, matter.Id, e);
            }
        }

        return Outcome<Matter>.Ok(matter);
    }

    /// <param name="keep">Reference fields the request left out: they keep their saved values (docs/specs/pilot-fields.md §2).</param>
    public async Task<Outcome<Matter>> UpdateAsync(Guid id, int version, MatterData data, Actor actor, CancellationToken ct, IReadOnlySet<string>? keep = null)
    {
        var matter = await db.Matters.Include(m => m.Client).ThenInclude(c => c.Person).Include(m => m.OtherReviewers).AsSplitQuery()
            .FirstOrDefaultAsync(m => m.Id == id, ct);
        if (matter is null)
        {
            return Outcome<Matter>.Missing();
        }

        Guid? Kept(string field, Guid? sent, Guid? saved) => keep?.Contains(field) == true ? saved : sent;
        data = data with
        {
            ResponsiblePartnerId = Kept("responsiblePartnerId", data.ResponsiblePartnerId, matter.ResponsiblePartnerId),
            RequestingProfessionalId = Kept("requestingProfessionalId", data.RequestingProfessionalId, matter.RequestingProfessionalId),
            OriginatingProfessionalId = Kept("originatingProfessionalId", data.OriginatingProfessionalId, matter.OriginatingProfessionalId),
            ReviewerProfessionalId = Kept("reviewerProfessionalId", data.ReviewerProfessionalId, matter.ReviewerProfessionalId),
            OfficeId = Kept("officeId", data.OfficeId, matter.OfficeId),
            PracticeAreaId = Kept("practiceAreaId", data.PracticeAreaId, matter.PracticeAreaId),
            PracticeSubareaId = Kept("practiceSubareaId", data.PracticeSubareaId, matter.PracticeSubareaId),
        };
        var othersSent = data.OtherReviewerIds is not null && keep?.Contains("otherReviewerIds") != true;
        if (!othersSent)
        {
            // Left out: kept, without the Responsible Partner or Matter Reviewer if one of them became that (Matter.SetOtherReviewers).
            data = data with { OtherReviewerIds = matter.OtherReviewerIdsInOrder() };
        }

        if (matter.Version != version)
        {
            return Outcome<Matter>.Conflict();
        }

        var problems = await ValidateAsync(matter.Client, matter.Id, data, matter.Status, matter.ClosedOn, matter.Number, actor, ct);
        problems.AddRange(await CheckReferencesAsync(data, matter, ct));
        if (othersSent)
        {
            problems.AddRange(await CheckOtherReviewersAsync(data, matter.OtherReviewers.Select(r => r.ProfessionalId).ToHashSet(), ct));
        }
        // A child Matter is billed by its parent's arrangements (billing-arrangements §2 rule 16): becoming one (or changing parent) is
        // refused while its coverage isn't on them; the editor offers to move it, through Billing, and saves again.
        if (problems.Count == 0 && data.ParentMatterId is { } parentId && parentId != matter.ParentMatterId)
        {
            foreach (var setup in billing)
            {
                if (await setup.ChildCoverageProblemAsync(matter.Id, parentId, ct) is { } reason)
                {
                    problems.Add(new("parentMatterId", "child-matter-rides-parent", reason));
                }
            }
        }

        if (problems.Count > 0)
        {
            return Outcome<Matter>.Invalid(problems);
        }

        var routeBefore = RouteKey(matter);
        var parentBefore = matter.ParentMatterId;
        matter.Update(data, actor.Login, clock.Now);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<Matter>.Conflict();
        }

        if (RouteKey(matter) != routeBefore)
        {
            await routes.NotifyAsync([matter.Id], ct); // the Matter review route (ADR-0053 §3)
        }

        if (matter.ParentMatterId is { } newParent && newParent != parentBefore)
        {
            foreach (var setup in billing)
            {
                await setup.OnParentSetAsync(matter.Id, newParent, actor.Login, ct); // Billing re-checks under its lock (rule 16)
            }
        }

        await LegalDataIssues.ResolveAfterMatterSaveAsync(dataIssues, matter.Id, actor.Login, ct);
        return Outcome<Matter>.Ok(matter);
    }

    /// <summary>close, reopen, block-time-entries, unblock-time-entries, block-expenses, unblock-expenses, deactivate, reactivate.</summary>
    public async Task<Outcome<Matter>> ChangeStatusAsync(Guid id, string action, string? reason, DateOnly? on, Actor actor, CancellationToken ct)
    {
        var matter = await db.Matters.Include(m => m.Client).ThenInclude(c => c.Person).Include(m => m.OtherReviewers).AsSplitQuery().FirstOrDefaultAsync(m => m.Id == id, ct);
        if (matter is null)
        {
            return Outcome<Matter>.Missing();
        }

        var why = reason ?? "";
        var now = clock.Now;
        if (action == "close")
        {
            var closedOn = on ?? clock.Today;
            if (closedOn > clock.Today)
            {
                return Outcome<Matter>.Invalid("on", "future-date", "The close date cannot be in the future.");
            }

            if (closedOn < matter.OpenedOn)
            {
                return Outcome<Matter>.Invalid("on", "before-open-date", "The close date cannot be before the open date.");
            }
        }
        try
        {
            StatusChange change = action switch
            {
                "close" => matter.Close(on ?? clock.Today, why, actor.Login, now),
                "reopen" => matter.Reopen(why, actor.Login, now),
                "block-time-entries" => matter.BlockTimeEntries(true, why, actor.Login, now),
                "unblock-time-entries" => matter.BlockTimeEntries(false, why, actor.Login, now),
                "block-expenses" => matter.BlockExpenses(true, why, actor.Login, now),
                "unblock-expenses" => matter.BlockExpenses(false, why, actor.Login, now),
                "deactivate" => matter.SetActive(false, why, actor.Login, now),
                "reactivate" => matter.SetActive(true, why, actor.Login, now),
                _ => throw new DomainException("unknown-action", $"Unknown action '{action}'."),
            };
            db.Add(change);
        }
        catch (DomainException e)
        {
            return Outcome<Matter>.Invalid(e.Code == "reason-required" ? "reason" : "status", e.Code, e.Message);
        }
        await db.SaveChangesAsync(ct);
        if (action is "close" or "reopen")
        {
            await LegalDataIssues.ResolveAfterStatusChangeAsync(dataIssues, LegalDataIssues.Matter, matter.Id, actor.Login, ct);
        }
        return Outcome<Matter>.Ok(matter);
    }

    public async Task<IReadOnlyList<StatusChange>> HistoryAsync(Guid id, CancellationToken ct) =>
        await db.MatterStatusChanges.AsNoTracking().Where(s => s.EntityId == id).OrderByDescending(s => s.ChangedAt).ToListAsync(ct);

    /// <summary>
    /// The Other Reviewers sent (time-review-by-matter.md §3.1): at most 20, not the Responsible Partner or the Matter Reviewer,
    /// and each one added now an active Professional of any Category (one already saved stays when it leaves, ADR-0028).
    /// </summary>
    private async Task<List<FieldProblem>> CheckOtherReviewersAsync(MatterData data, IReadOnlySet<Guid> saved, CancellationToken ct)
    {
        const string path = "otherReviewerIds";
        var ids = (data.OtherReviewerIds ?? []).Distinct().ToList();
        if (ids.Count > MatterReviewer.Limit)
        {
            return [new(path, "too-many-reviewers", $"At most {MatterReviewer.Limit} other reviewers on a Matter.")];
        }

        if (ids.Any(id => id == data.ResponsiblePartnerId || id == data.ReviewerProfessionalId))
        {
            return [new(path, "already-reviewer", "The Responsible Partner and the Matter Reviewer already review this Matter; don't add them again.")];
        }

        var added = ids.Where(id => !saved.Contains(id)).ToList();
        if (added.Count == 0)
        {
            return [];
        }

        var found = await professionals.GetAsync(added, clock.Today, ct);
        foreach (var id in added)
        {
            if (!found.TryGetValue(id, out var professional))
            {
                return [new(path, "not-found", "This Professional does not exist.")];
            }

            if (!professional.Active)
            {
                return [new(path, "professional-left", $"{professional.Initials} does not work for the firm today; choose an active Professional.")];
            }
        }

        return [];
    }

    /// <summary>The Professionals and Reference List entries, when new or changed (docs/specs/pilot-fields.md §2).</summary>
    private async Task<List<FieldProblem>> CheckReferencesAsync(MatterData data, Matter? saved, CancellationToken ct)
    {
        var problems = await references.CheckAsync(
        [
            new("responsiblePartnerId", data.ResponsiblePartnerId, saved?.ResponsiblePartnerId, Responsible: true),
            new("requestingProfessionalId", data.RequestingProfessionalId, saved?.RequestingProfessionalId, Responsible: false),
            new("originatingProfessionalId", data.OriginatingProfessionalId, saved?.OriginatingProfessionalId, Responsible: false),
            new("reviewerProfessionalId", data.ReviewerProfessionalId, saved?.ReviewerProfessionalId, Responsible: true),
        ],
        [
            new("officeId", ReferenceList.Office, data.OfficeId, saved?.OfficeId),
            new("practiceAreaId", ReferenceList.PracticeArea, data.PracticeAreaId, saved?.PracticeAreaId),
            new("practiceSubareaId", ReferenceList.PracticeSubarea, data.PracticeSubareaId, saved?.PracticeSubareaId),
        ],
        ct);
        if ((data.PracticeAreaId != saved?.PracticeAreaId || data.PracticeSubareaId != saved?.PracticeSubareaId)
            && await references.CheckSubareaAsync(data.PracticeAreaId, data.PracticeSubareaId, ct) is { } subarea)
        {
            problems.Add(subarea);
        }

        return problems;
    }

    private async Task<List<FieldProblem>> ValidateAsync(
        Client client, Guid? matterId, MatterData data, OpenStatus status, DateOnly? closedOn, string number, Actor actor, CancellationToken ct)
    {
        var problems = new List<FieldProblem>();
        var title = Matter.Normalize(data.Title ?? "");
        if (title.Length == 0)
        {
            problems.Add(new("title", "required", "The title is required."));
        }
        else if (title.Length > 200)
        {
            problems.Add(new("title", "too-long", "At most 200 characters."));
        }
        else if (await db.Matters.AnyAsync(m => m.ClientId == client.Id && m.NormalizedTitle == title && m.Id != matterId, ct))
        {
            problems.Add(new("title", "duplicate-title", "This Client already has a Matter with this title."));
        }

        if (data.OpenedOn > clock.Today)
        {
            problems.Add(new("openedOn", "future-date", "The open date cannot be in the future."));
        }

        if (closedOn is { } c && c < data.OpenedOn)
        {
            problems.Add(new("openedOn", "after-close-date", "The open date cannot be after the close date."));
        }

        if (data.ParentMatterId is { } parentId)
        {
            if (parentId == matterId)
            {
                problems.Add(new("parentMatterId", "self-parent", "A Matter cannot be its own parent."));
            }
            else if (await db.Matters.AsNoTracking().FirstOrDefaultAsync(m => m.Id == parentId, ct) is not { } parent)
            {
                problems.Add(new("parentMatterId", "not-found", "The parent Matter does not exist."));
            }
            else if (parent.ClientId != client.Id)
            {
                problems.Add(new("parentMatterId", "other-client", "The parent Matter must belong to the same Client."));
            }
            else if (matterId is { } id && await IsDescendantAsync(parentId, id, ct))
            {
                problems.Add(new("parentMatterId", "cycle", "The parent Matter cannot be one of this Matter's own sub-Matters."));
            }
        }

        var record = new Dictionary<string, object?>
        {
            ["number"] = number,
            ["title"] = data.Title,
            ["description"] = data.Description,
            ["status"] = status.ToString(),
            ["openedOn"] = data.OpenedOn,
            ["closedOn"] = closedOn,
            ["confidential"] = data.Confidential,
            ["responsiblePartnerId"] = data.ResponsiblePartnerId?.ToString(),
            ["requestingProfessionalId"] = data.RequestingProfessionalId?.ToString(),
            ["originatingProfessionalId"] = data.OriginatingProfessionalId?.ToString(),
            ["reviewerProfessionalId"] = data.ReviewerProfessionalId?.ToString(),
            ["officeId"] = data.OfficeId?.ToString(),
            ["practiceAreaId"] = data.PracticeAreaId?.ToString(),
            ["practiceSubareaId"] = data.PracticeSubareaId?.ToString(),
            ["client"] = new Dictionary<string, object?>
            {
                ["code"] = client.Code,
                ["name"] = client.Person.Name,
                ["kind"] = client.Person.Kind.ToString(),
                ["stage"] = client.Stage.ToString(),
            },
            ["custom"] = JsonPlain.ToDictionary(data.CustomFields),
        };
        var configured = await records.ValidateAsync(MatterEntity.EntityName, record, actor.ToLayoutUser(), clock.Today, ct);
        problems.AddRange(configured.Select(p => new FieldProblem(p.Path, p.Code, p.Message)));
        return problems;
    }

    /// <summary>What the Matter review route reads from a Matter, as one comparable text (it ignores the Other Reviewers' order).</summary>
    private static string RouteKey(Matter m) =>
        $"{m.ResponsiblePartnerId}|{m.ReviewerProfessionalId}|{string.Join(",", m.OtherReviewers.Select(r => r.ProfessionalId).Order())}|{m.Code}|{m.ClientId}";

    [Microsoft.Extensions.Logging.LoggerMessage(Level = Microsoft.Extensions.Logging.LogLevel.Error, Message = "The Billing Arrangement of new Matter {MatterId} was not created; it will be repaired")]
    private static partial void LogBillingSetupFailed(Microsoft.Extensions.Logging.ILogger logger, Guid matterId, Exception exception);

    private async Task<bool> IsDescendantAsync(Guid candidate, Guid ancestor, CancellationToken ct)
    {
        var depth = 0;
        for (Guid? current = candidate; current is { } id && depth++ < 100;)
        {
            if (id == ancestor)
            {
                return true;
            }

            current = await db.Matters.AsNoTracking().Where(m => m.Id == id).Select(m => m.ParentMatterId).FirstOrDefaultAsync(ct);
        }
        return false;
    }
}

/// <param name="Reviewers">The <c>reviewerAny</c> conditions: Professional ids (not Matter ids) kept or left out.</param>
/// <param name="FullTaxIds">The searcher may see CPFs (persons.view-tax-ids): only then does a CPF typed in the search find its Client.</param>
public sealed record MatterQuery(
    Guid? ClientId, string? Search, OpenStatus? Status, bool? Active, string? After, int PageSize, bool? Blocked = null, bool? Confidential = null, bool? WithIssues = null,
    IReadOnlyList<MatterIdFilter>? MatterIds = null, IReadOnlyList<MatterIdFilter>? Reviewers = null, bool FullTaxIds = false, bool Count = true);

/// <summary>Matters kept (or, with <paramref name="Exclude"/>, left out) by id: what another module's filter resolved to.</summary>
public sealed record MatterIdFilter(IReadOnlyList<Guid> Ids, bool Exclude);

public sealed record MatterListItem(
    Guid Id, string Code, string Number, string Title, Guid ClientId, string ClientCode, string ClientName, OpenStatus Status, bool Active,
    bool TimeEntriesBlocked, bool ExpensesBlocked, DateOnly OpenedOn, int OpenIssues,
    [property: System.Text.Json.Serialization.JsonIgnore] MatterProfessionalIds Ids,
    ProfessionalRef? ResponsiblePartner, ProfessionalRef? RequestingProfessional, ProfessionalRef? OriginatingProfessional, ProfessionalRef? ReviewerProfessional,
    EntryRef? Office, EntryRef? PracticeArea, EntryRef? PracticeSubarea, IReadOnlyList<MatterArrangement>? BillingArrangements = null,
    [property: System.Text.Json.Serialization.JsonIgnore] IReadOnlyList<ProfessionalRef>? OtherReviewers = null, ParentMatterRef? ParentMatter = null)
{
    internal IEnumerable<Guid> ProfessionalIds => new[] { Ids.Responsible, Ids.Requesting, Ids.Originating, Ids.Reviewer }.OfType<Guid>();

    internal MatterListItem WithNames(IReadOnlyDictionary<Guid, ProfessionalSummary> people) => this with
    {
        ResponsiblePartner = ProfessionalRef.Of(Ids.Responsible, people),
        RequestingProfessional = ProfessionalRef.Of(Ids.Requesting, people),
        OriginatingProfessional = ProfessionalRef.Of(Ids.Originating, people),
        ReviewerProfessional = ProfessionalRef.Of(Ids.Reviewer, people),
    };
}

/// <summary>A Matter's Parent Matter as the list shows it ("Caso principal").</summary>
public sealed record ParentMatterRef(Guid Id, string Code, string Title);

/// <summary>A Matter's Professional ids, as the list reads them before their names (ADR-0051 §5).</summary>
public sealed record MatterProfessionalIds(Guid? Responsible, Guid? Requesting, Guid? Originating, Guid? Reviewer);

/// <summary>The Professionals and entries a Matter shows.</summary>
public sealed record MatterReferenceViews(
    ProfessionalRef? ResponsiblePartner, ProfessionalRef? RequestingProfessional, ProfessionalRef? OriginatingProfessional, ProfessionalRef? ReviewerProfessional,
    EntryRef? Office, EntryRef? PracticeArea, EntryRef? PracticeSubarea, IReadOnlyList<ProfessionalRef> OtherReviewers);

/// <summary>
/// A page of the Matters list: <paramref name="Next"/> is the cursor of the next page (<c>after=</c>), null on the last one;
/// <paramref name="Total"/> and <paramref name="Counts"/> only when counted (the first page, or <c>count=true</c>), null otherwise.
/// <paramref name="Partial"/>: a search of common words only, bounded to the matches among the first
/// Matters its least common word finds; the counts are of those (shown "25+"), and another word or filter finds the rest.
/// </summary>
public sealed record MatterPage(IReadOnlyList<MatterListItem> Items, int? Total, string? Next, int PageSize, StatusCounts? Counts, bool Partial = false);
