using System.Globalization;
using System.Linq.Expressions;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Legal.Application;

/// <summary>Matters and their Payors (docs/specs/clients-and-matters.md, ADR-0024).</summary>
internal sealed class MatterService(LegalDbContext db, IRecordValidator records, LegalClock clock, IDataIssues dataIssues)
{
    /// <summary>The fields the Matters list may be sorted and filtered by (docs/ux/list-parity.md).</summary>
    public static readonly ListFields<Matter> Fields = new ListFields<Matter>()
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
        return ListExport.Of(await query.CountAsync(ct), () => ListSnapshot.ReadAsync(db.Database, () => criteria.Order(query, db.Database).Select(ToListItem).AsAsyncEnumerable(), ct), [
            ("client_code", r => r.ClientCode), ("client_name", r => r.ClientName), ("number", r => r.Number), ("title", r => r.Title),
            ("status", r => r.Status.ToString()), ("active", r => r.Active), ("time_entries_blocked", r => r.TimeEntriesBlocked),
            ("expenses_blocked", r => r.ExpensesBlocked), ("opened_on", r => r.OpenedOn), ("open_issues", r => r.OpenIssues)]);
    }

    private static readonly Expression<Func<Matter, MatterListItem>> ToListItem = m => new MatterListItem(
        m.Id, m.Number, m.Title, m.ClientId, m.Client.Code, m.Client.Person.Name, m.Status, m.Active,
        m.TimeEntriesBlocked, m.ExpensesBlocked, m.OpenedOn, m.OpenDataIssues);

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
        await db.Matters.AsNoTracking().Include(m => m.Client).ThenInclude(c => c.Person).FirstOrDefaultAsync(m => m.Id == id, ct);

    public async Task<Outcome<Matter>> CreateAsync(Guid clientId, MatterData data, Actor actor, CancellationToken ct)
    {
        var client = await db.Clients.Include(c => c.Person).ThenInclude(p => p.Addresses).FirstOrDefaultAsync(c => c.Id == clientId, ct);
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

        // A new Matter starts with its Client's Person paying 100%, at the main address.
        if (data.Payors.Count == 0)
        {
            data = data with { Payors = [new PayorData(client.PersonId, client.Person.Addresses.FirstOrDefault(a => a.Main)?.Id, 100m)] };
        }

        data = data with { Payors = await WithMainAddressesAsync(data.Payors, ct) };
        var problems = await ValidateAsync(client, matterId: null, data, OpenStatus.Open, closedOn: null, number: "", actor, ct);
        if (problems.Count > 0)
        {
            return Outcome<Matter>.Invalid(problems);
        }

        var number = (await db.NextAsync($"matter:{client.Id}", ct)).ToString(CultureInfo.InvariantCulture);
        var matter = Matter.Create(client, number, data, actor.Login, clock.Now);
        db.Matters.Add(matter);
        await db.SaveChangesAsync(ct);
        return Outcome<Matter>.Ok(matter);
    }

    public async Task<Outcome<Matter>> UpdateAsync(Guid id, int version, MatterData data, Actor actor, CancellationToken ct)
    {
        var matter = await db.Matters.Include(m => m.Client).ThenInclude(c => c.Person).FirstOrDefaultAsync(m => m.Id == id, ct);
        if (matter is null)
        {
            return Outcome<Matter>.Missing();
        }

        if (matter.Version != version)
        {
            return Outcome<Matter>.Conflict();
        }

        data = data with { Payors = await WithMainAddressesAsync(data.Payors, ct) };
        var problems = await ValidateAsync(matter.Client, matter.Id, data, matter.Status, matter.ClosedOn, matter.Number, actor, ct);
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
        var matter = await db.Matters.Include(m => m.Client).ThenInclude(c => c.Person).FirstOrDefaultAsync(m => m.Id == id, ct);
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

    /// <summary>Names of the given Persons, for showing a Matter's Payors.</summary>
    public async Task<Dictionary<Guid, string>> PersonNamesAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var list = ids.Distinct().ToList();
        return await db.Persons.AsNoTracking().Where(p => list.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name, ct);
    }

    public async Task<IReadOnlyList<StatusChange>> HistoryAsync(Guid id, CancellationToken ct) =>
        await db.MatterStatusChanges.AsNoTracking().Where(s => s.EntityId == id).OrderByDescending(s => s.ChangedAt).ToListAsync(ct);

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

        problems.AddRange(await ValidatePayorsAsync(data.Payors, ct));

        var record = new Dictionary<string, object?>
        {
            ["number"] = number,
            ["title"] = data.Title,
            ["description"] = data.Description,
            ["status"] = status.ToString(),
            ["openedOn"] = data.OpenedOn,
            ["closedOn"] = closedOn,
            ["confidential"] = data.Confidential,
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

    private async Task<IEnumerable<FieldProblem>> ValidatePayorsAsync(IReadOnlyList<PayorData> payors, CancellationToken ct)
    {
        var problems = new List<FieldProblem>();
        if (payors.Count == 0)
        {
            problems.Add(new("payors", "required", "A Matter needs at least one Payor."));
            return problems;
        }
        var personIds = payors.Select(p => p.PersonId).Distinct().ToList();
        var persons = await db.Persons.AsNoTracking().Include(p => p.Addresses).Where(p => personIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        for (var i = 0; i < payors.Count; i++)
        {
            var payor = payors[i];
            if (!persons.TryGetValue(payor.PersonId, out var person))
            {
                problems.Add(new($"payors[{i}].personId", "not-found", "This Person does not exist."));
            }
            else if (person.MergedIntoId is not null)
            {
                problems.Add(new($"payors[{i}].personId", "merged-person", "This Person was merged into another; choose the kept Person."));
            }
            else if (payor.AddressId is { } addressId && person.Addresses.All(a => a.Id != addressId))
            {
                problems.Add(new($"payors[{i}].addressId", "not-found", "The address must be one of the Payor's addresses."));
            }

            if (payor.Share <= 0 || payor.Share > 100 || decimal.Round(payor.Share, 2) != payor.Share)
            {
                problems.Add(new($"payors[{i}].share", "invalid-share", "The share must be more than 0 and at most 100, with up to two decimals."));
            }

            if (payors.Take(i).Any(p => p.PersonId == payor.PersonId))
            {
                problems.Add(new($"payors[{i}].personId", "duplicate-payor", "This Person is already a Payor of the Matter."));
            }
        }
        var total = payors.Sum(p => p.Share);
        if (problems.Count == 0 && total != 100m)
        {
            problems.Add(new("payors", "shares-not-100", $"The Payors' shares add up to {total.ToString("0.00", CultureInfo.InvariantCulture)}%; they must add up to 100%."));
        }

        return problems;
    }

    /// <summary>A Payor sent without an address is billed at its Person's main address (if it has one).</summary>
    private async Task<IReadOnlyList<PayorData>> WithMainAddressesAsync(IReadOnlyList<PayorData> payors, CancellationToken ct)
    {
        var missing = payors.Where(p => p.AddressId is null).Select(p => p.PersonId).Distinct().ToList();
        if (missing.Count == 0)
        {
            return payors;
        }

        var main = await db.Persons.AsNoTracking().Where(p => missing.Contains(p.Id))
            .Select(p => new { p.Id, Main = p.Addresses.Where(a => a.Main).Select(a => (Guid?)a.Id).FirstOrDefault() })
            .ToDictionaryAsync(p => p.Id, p => p.Main, ct);
        return payors.Select(p => p.AddressId is null && main.GetValueOrDefault(p.PersonId) is { } a ? p with { AddressId = a } : p).ToList();
    }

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
    Guid Id, string Number, string Title, Guid ClientId, string ClientCode, string ClientName, OpenStatus Status, bool Active,
    bool TimeEntriesBlocked, bool ExpensesBlocked, DateOnly OpenedOn, int OpenIssues);

public sealed record MatterPage(IReadOnlyList<MatterListItem> Items, int Total, int Page, int PageSize, StatusCounts Counts);
