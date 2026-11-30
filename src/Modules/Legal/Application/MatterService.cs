using System.Linq.Expressions;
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
    MatterNumbering numbering, ITenantSettings settings)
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
        .ThenBy(m => m.Id)
        .SortByDefault("clientName,clientCode,number");

    public async Task<MatterPage> ListAsync(MatterQuery q, ListCriteria<Matter> criteria, CancellationToken ct)
    {
        var pageSize = Math.Clamp(q.PageSize, 1, 100);
        var page = Math.Max(q.Page, 1);
        var query = Filtered(q, criteria);

        // Counts per status for the status tabs, with every other filter applied (docs/ux/reference-patterns.md).
        var counts = await query.GroupBy(m => m.Status).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        if (q.Status is { } status)
        {
            query = query.Where(m => m.Status == status);
        }
        var total = await query.CountAsync(ct);
        var items = await criteria.Order(query, db.Database)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(ToListItem)
            .ToListAsync(ct);
        // The Professionals' names, one directory call per page (ADR-0051 §5).
        var people = await professionals.GetAsync(items.SelectMany(i => i.ProfessionalIds).ToList(), clock.Today, ct);
        items = items.Select(i => i.WithNames(people)).ToList();
        return new MatterPage(items, total, page, pageSize, StatusCounts.From(counts));
    }

    /// <summary>Every Matter the list shows with these filters, in its order, as a CSV export.</summary>
    public async Task<ListExport> ExportAsync(MatterQuery q, ListCriteria<Matter> criteria, CancellationToken ct)
    {
        var query = Filtered(q, criteria);
        if (q.Status is { } status)
        {
            query = query.Where(m => m.Status == status);
        }
        // The Professionals of the whole export in one query (the four columns' union, distinct: at most one row per
        // Professional), then one directory call (Spec §4).
        var ids = await query.Select(m => m.ResponsiblePartnerId)
            .Concat(query.Select(m => m.RequestingProfessionalId))
            .Concat(query.Select(m => m.OriginatingProfessionalId))
            .Concat(query.Select(m => m.ReviewerProfessionalId))
            .Where(id => id != null).Distinct().Select(id => id!.Value).ToListAsync(ct);

        var people = await professionals.GetAsync(ids, clock.Today, ct);
        string? Initials(Guid? id) => ProfessionalRef.Of(id, people)?.Initials;
        string? Name(Guid? id) => ProfessionalRef.Of(id, people)?.Name;
        return ListExport.Of(await query.CountAsync(ct), () => ListSnapshot.ReadAsync(db.Database, () => criteria.Order(query, db.Database).Select(ToListItem).AsAsyncEnumerable(), ct), [
            ("code", r => r.Code), ("client_code", r => r.ClientCode), ("client_name", r => r.ClientName), ("number", r => r.Number), ("title", r => r.Title),
            ("status", r => r.Status.ToString()), ("active", r => r.Active), ("time_entries_blocked", r => r.TimeEntriesBlocked),
            ("expenses_blocked", r => r.ExpensesBlocked), ("opened_on", r => r.OpenedOn), ("open_issues", r => r.OpenIssues),
            ("responsible_partner_initials", r => Initials(r.Ids.Responsible)), ("responsible_partner", r => Name(r.Ids.Responsible)),
            ("requesting_professional_initials", r => Initials(r.Ids.Requesting)), ("requesting_professional", r => Name(r.Ids.Requesting)),
            ("originating_professional_initials", r => Initials(r.Ids.Originating)), ("originating_professional", r => Name(r.Ids.Originating)),
            ("reviewer_initials", r => Initials(r.Ids.Reviewer)), ("reviewer", r => Name(r.Ids.Reviewer)),
            ("office_code", r => r.Office?.Code), ("office", r => r.Office?.Name),
            ("practice_area_code", r => r.PracticeArea?.Code), ("practice_area", r => r.PracticeArea?.Name),
            ("practice_subarea_code", r => r.PracticeSubarea?.Code), ("practice_subarea", r => r.PracticeSubarea?.Name)]);
    }

    private static readonly Expression<Func<Matter, MatterListItem>> ToListItem = m => new MatterListItem(
        m.Id, m.Code, m.Number, m.Title, m.ClientId, m.Client.Code, m.Client.Person.Name, m.Status, m.Active,
        m.TimeEntriesBlocked, m.ExpensesBlocked, m.OpenedOn, m.OpenDataIssues,
        new MatterProfessionalIds(m.ResponsiblePartnerId, m.RequestingProfessionalId, m.OriginatingProfessionalId, m.ReviewerProfessionalId),
        null, null, null, null,
        m.Office == null ? null : new EntryRef(m.Office.Id, m.Office.Code, m.Office.Name, m.Office.NameEn, m.Office.NameEs),
        m.PracticeArea == null ? null : new EntryRef(m.PracticeArea.Id, m.PracticeArea.Code, m.PracticeArea.Name, m.PracticeArea.NameEn, m.PracticeArea.NameEs),
        m.PracticeSubarea == null ? null : new EntryRef(m.PracticeSubarea.Id, m.PracticeSubarea.Code, m.PracticeSubarea.Name, m.PracticeSubarea.NameEn, m.PracticeSubarea.NameEs));

    /// <summary>The list's filters, except the status (the status tabs count across it).</summary>
    private IQueryable<Matter> Filtered(MatterQuery q, ListCriteria<Matter> criteria)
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
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var pattern = $"%{q.Search.Trim().ToUpperInvariant()}%"; // upper-case LIKE works on PostgreSQL and Oracle (ADR-0026)
            query = query.Where(m => EF.Functions.Like(m.Title.ToUpper(), pattern) || EF.Functions.Like(m.Number.ToUpper(), pattern)
                || EF.Functions.Like(m.Client.Code.ToUpper(), pattern) || EF.Functions.Like(m.Client.Person.Name.ToUpper(), pattern));
        }

        return criteria.Filter(query);
    }

    public async Task<Matter?> GetAsync(Guid id, CancellationToken ct) =>
        await db.Matters.AsNoTracking().Include(m => m.Client).ThenInclude(c => c.Person).AsSplitQuery().FirstOrDefaultAsync(m => m.Id == id, ct);

    /// <summary>The Professionals and Reference List entries a Matter shows (docs/specs/pilot-fields.md §2).</summary>
    public async Task<MatterReferenceViews> ReferencesAsync(Matter m, CancellationToken ct)
    {
        var people = await professionals.GetAsync(
            new[] { m.ResponsiblePartnerId, m.RequestingProfessionalId, m.OriginatingProfessionalId, m.ReviewerProfessionalId }.OfType<Guid>().ToList(), clock.Today, ct);
        async Task<EntryRef?> Entry(ReferenceList list, Guid? id) => id is { } i
            ? await ReferenceListDirectory.Entries(db, list).Where(e => e.Id == i).Select(e => new EntryRef(e.Id, e.Code, e.Name, e.NameEn, e.NameEs)).FirstOrDefaultAsync(ct)
            : null;
        return new MatterReferenceViews(
            ProfessionalRef.Of(m.ResponsiblePartnerId, people), ProfessionalRef.Of(m.RequestingProfessionalId, people),
            ProfessionalRef.Of(m.OriginatingProfessionalId, people), ProfessionalRef.Of(m.ReviewerProfessionalId, people),
            await Entry(ReferenceList.Office, m.OfficeId), await Entry(ReferenceList.PracticeArea, m.PracticeAreaId),
            await Entry(ReferenceList.PracticeSubarea, m.PracticeSubareaId));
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

        // Its own Billing Arrangement: the Client's Person pays 100%, at its main address (ADR-0045 §2).
        var created = new NewMatter(matter.Id, matter.Number, matter.Title, matter.OpenedOn, client.Id, client.PersonId,
            client.Person.Addresses.FirstOrDefault(a => a.Main)?.Id);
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
        var matter = await db.Matters.Include(m => m.Client).ThenInclude(c => c.Person).AsSplitQuery().FirstOrDefaultAsync(m => m.Id == id, ct);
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

        if (matter.Version != version)
        {
            return Outcome<Matter>.Conflict();
        }

        var problems = await ValidateAsync(matter.Client, matter.Id, data, matter.Status, matter.ClosedOn, matter.Number, actor, ct);
        problems.AddRange(await CheckReferencesAsync(data, matter, ct));
        if (problems.Count > 0)
        {
            return Outcome<Matter>.Invalid(problems);
        }

        matter.Update(data, actor.Login, clock.Now);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<Matter>.Conflict();
        }
        await LegalDataIssues.ResolveAfterMatterSaveAsync(dataIssues, matter.Id, actor.Login, ct);
        return Outcome<Matter>.Ok(matter);
    }

    /// <summary>close, reopen, block-time-entries, unblock-time-entries, block-expenses, unblock-expenses, deactivate, reactivate.</summary>
    public async Task<Outcome<Matter>> ChangeStatusAsync(Guid id, string action, string? reason, DateOnly? on, Actor actor, CancellationToken ct)
    {
        var matter = await db.Matters.Include(m => m.Client).ThenInclude(c => c.Person).AsSplitQuery().FirstOrDefaultAsync(m => m.Id == id, ct);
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

public sealed record MatterQuery(
    Guid? ClientId, string? Search, OpenStatus? Status, bool? Active, int Page, int PageSize, bool? Blocked = null, bool? Confidential = null, bool? WithIssues = null);

public sealed record MatterListItem(
    Guid Id, string Code, string Number, string Title, Guid ClientId, string ClientCode, string ClientName, OpenStatus Status, bool Active,
    bool TimeEntriesBlocked, bool ExpensesBlocked, DateOnly OpenedOn, int OpenIssues,
    [property: System.Text.Json.Serialization.JsonIgnore] MatterProfessionalIds Ids,
    ProfessionalRef? ResponsiblePartner, ProfessionalRef? RequestingProfessional, ProfessionalRef? OriginatingProfessional, ProfessionalRef? ReviewerProfessional,
    EntryRef? Office, EntryRef? PracticeArea, EntryRef? PracticeSubarea)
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

/// <summary>A Matter's Professional ids, as the list reads them before their names (ADR-0051 §5).</summary>
public sealed record MatterProfessionalIds(Guid? Responsible, Guid? Requesting, Guid? Originating, Guid? Reviewer);

/// <summary>The Professionals and entries a Matter shows.</summary>
public sealed record MatterReferenceViews(
    ProfessionalRef? ResponsiblePartner, ProfessionalRef? RequestingProfessional, ProfessionalRef? OriginatingProfessional, ProfessionalRef? ReviewerProfessional,
    EntryRef? Office, EntryRef? PracticeArea, EntryRef? PracticeSubarea);

public sealed record MatterPage(IReadOnlyList<MatterListItem> Items, int Total, int Page, int PageSize, StatusCounts Counts);
