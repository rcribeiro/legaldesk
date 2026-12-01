using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>
/// A Matter's Rate Terms by month and a Client's default Rate Table (ADR-0039; docs/specs/rates-and-valuation.md, "Matter Rate
/// Terms"). Read with <c>rates.view</c>, changed with <c>rates.edit</c>; every change is a <see cref="RateChange"/> row.
/// </summary>
internal sealed class MatterRateTermsService(BillingDbContext db, BillingClock clock, IMatterDirectory matters, IClientDirectory clients)
{
    public const decimal MaxAmount = RateTableService.MaxRate;

    /// <summary>The lock a Matter's terms are saved under, so two saves can't both pass the month check.</summary>
    public static string LockKey(Guid matterId) => $"rate-terms:{matterId:N}";

    public async Task<MatterRateTermsView?> GetAsync(Guid matterId, CancellationToken ct)
    {
        if ((await matters.GetAsync([matterId], ct)).GetValueOrDefault(matterId) is not { } matter)
        {
            return null;
        }

        var rows = await db.MatterRateTerms.AsNoTracking().Where(t => t.MatterId == matterId).OrderBy(t => t.EffectiveFrom).ToListAsync(ct);
        var clientDefault = await db.ClientRateDefaults.AsNoTracking().FirstOrDefaultAsync(d => d.ClientId == matter.ClientId, ct);
        var tableIds = rows.Select(r => r.RateTableId).Append(clientDefault?.RateTableId ?? Guid.Empty).Distinct().ToList();
        var tables = await db.RateTables.AsNoTracking().Where(t => tableIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, ct);
        return new(matterId, matter.ParentMatterId is not null, rows, tables, clientDefault?.RateTableId);
    }

    public async Task<IReadOnlyList<RateChange>> HistoryAsync(Guid matterId, CancellationToken ct) =>
        await db.RateChanges.AsNoTracking().Where(c => c.Subject == RateSubject.MatterRateTerms && c.SubjectId == matterId)
            .OrderByDescending(c => c.ChangedAt).ThenByDescending(c => c.Id).Take(500).ToListAsync(ct);

    /// <summary>
    /// Replaces a Matter's terms with <paramref name="rows"/>: rows with an id are updated (their version checked), rows without one
    /// added, stored rows left out removed. All or nothing. <paramref name="knownIds"/> are the rows the User loaded (by default the
    /// rows sent): a stored row the User never saw (added by someone else meanwhile) makes it a conflict, never a silent delete.
    /// </summary>
    public async Task<Outcome<MatterRateTermsView>> SaveAsync(
        Guid matterId, IReadOnlyList<MatterRateTermsInput> rows, IReadOnlyCollection<Guid>? knownIds, Actor actor, CancellationToken ct)
    {
        if ((await matters.GetAsync([matterId], ct)).GetValueOrDefault(matterId) is null)
        {
            return Outcome<MatterRateTermsView>.Missing();
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.NextAsync(LockKey(matterId), ct);
        var stored = await db.MatterRateTerms.Where(t => t.MatterId == matterId).ToListAsync(ct);
        var known = (knownIds ?? [.. rows.Where(r => r.Id is not null).Select(r => r.Id!.Value)]).ToHashSet();
        if (stored.Any(s => !known.Contains(s.Id)))
        {
            return Outcome<MatterRateTermsView>.Conflict();
        }
        var tableIds = rows.Where(r => r.RateTableId is not null).Select(r => r.RateTableId!.Value).Concat(stored.Select(s => s.RateTableId)).Distinct().ToList();
        var tables = await db.RateTables.AsNoTracking().Where(t => tableIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, ct);

        var problems = new List<FieldProblem>();
        var months = new HashSet<DateOnly>();
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var existing = row.Id is { } id ? stored.FirstOrDefault(s => s.Id == id) : null;
            if (row.Id is not null && existing is null)
            {
                return Outcome<MatterRateTermsView>.Conflict(); // removed by someone else meanwhile
            }

            if (existing is not null && existing.Version != row.Version)
            {
                return Outcome<MatterRateTermsView>.Conflict();
            }

            if (row.EffectiveFrom is not { } month)
            {
                problems.Add(new($"terms[{i}].effectiveFrom", "required", "Choose the month the terms start in."));
            }
            else if (!months.Add(Months.Start(month)))
            {
                problems.Add(new($"terms[{i}].effectiveFrom", "duplicate-month", "Another row of this Matter starts in the same month."));
            }

            if (row.RateTableId is not { } tableId || !tables.TryGetValue(tableId, out var table))
            {
                problems.Add(new($"terms[{i}].rateTableId", "required", "Choose the Rate Table."));
            }
            else if (!table.Active && existing?.RateTableId != tableId)
            {
                problems.Add(new($"terms[{i}].rateTableId", "inactive-table", "This Rate Table is inactive; choose an active one."));
            }

            var tariff = row.HourlyTariff ?? HourlyTariff.None;
            if (!Enum.IsDefined(tariff))
            {
                problems.Add(new($"terms[{i}].hourlyTariff", "invalid-tariff", "Choose none, flat or maximum."));
            }
            else if (tariff != HourlyTariff.None)
            {
                if (row.TariffAmount is not { } amount)
                {
                    problems.Add(new($"terms[{i}].tariffAmount", "required", "Type the hourly rate of the flat or maximum tariff."));
                }
                else if (amount < 0 || amount > MaxAmount || decimal.Round(amount, 4) != amount)
                {
                    problems.Add(new($"terms[{i}].tariffAmount", "invalid-rate", "A rate is zero or more, with at most 4 decimal places."));
                }
            }
        }

        if (problems.Count > 0)
        {
            return Outcome<MatterRateTermsView>.Invalid(problems);
        }

        var now = clock.Now;
        var changed = false;
        foreach (var gone in stored.Where(s => rows.All(r => r.Id != s.Id)).ToList())
        {
            db.MatterRateTerms.Remove(gone);
            db.RateChanges.Add(RateChange.Record(RateSubject.MatterRateTerms, matterId, RateChangeKind.Removed, gone.EffectiveFrom,
                Merge(Describe(gone, tables), null), actor.Login, now));
            changed = true;
        }

        foreach (var row in rows)
        {
            if (row.Id is { } id)
            {
                var existing = stored.First(s => s.Id == id);
                var data = row.ToData(existing.InheritParentRules); // omitted: keeps the stored value
                if (existing.SameAs(data))
                {
                    continue;
                }

                var before = Describe(existing, tables);
                existing.Update(data, actor.Login, now);
                db.RateChanges.Add(RateChange.Record(RateSubject.MatterRateTerms, matterId, RateChangeKind.Updated, existing.EffectiveFrom,
                    Merge(before, Describe(existing, tables)), actor.Login, now));
            }
            else
            {
                var terms = MatterRateTerms.Create(matterId, row.ToData(true), actor.Login, now);
                db.MatterRateTerms.Add(terms);
                db.RateChanges.Add(RateChange.Record(RateSubject.MatterRateTerms, matterId, RateChangeKind.Created, terms.EffectiveFrom,
                    Merge(null, Describe(terms, tables)), actor.Login, now));
            }

            changed = true;
        }

        if (changed)
        {
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Outcome<MatterRateTermsView>.Conflict();
            }

            await transaction.CommitAsync(ct);
        }

        db.ChangeTracker.Clear();
        return Outcome<MatterRateTermsView>.Ok((await GetAsync(matterId, ct))!);
    }

    public async Task<ClientRateDefaultView?> GetClientDefaultAsync(Guid clientId, CancellationToken ct)
    {
        if (!(await clients.GetAsync([clientId], ct)).ContainsKey(clientId))
        {
            return null;
        }

        var row = await db.ClientRateDefaults.AsNoTracking().FirstOrDefaultAsync(d => d.ClientId == clientId, ct);
        var table = row is null ? null : await db.RateTables.AsNoTracking().FirstOrDefaultAsync(t => t.Id == row.RateTableId, ct);
        return new(clientId, row?.Version ?? 0, table);
    }

    /// <summary>Sets or clears a Client's default Rate Table; existing Matters keep theirs (the default is copied, never inherited).</summary>
    public async Task<Outcome<ClientRateDefaultView>> SaveClientDefaultAsync(Guid clientId, int version, Guid? tableId, Actor actor, CancellationToken ct)
    {
        if (!(await clients.GetAsync([clientId], ct)).ContainsKey(clientId))
        {
            return Outcome<ClientRateDefaultView>.Missing();
        }

        var row = await db.ClientRateDefaults.FirstOrDefaultAsync(d => d.ClientId == clientId, ct);
        if ((row?.Version ?? 0) != version)
        {
            return Outcome<ClientRateDefaultView>.Conflict();
        }

        RateTable? table = null;
        if (tableId is { } id)
        {
            table = await db.RateTables.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, ct);
            if (table is null || !table.Active && row?.RateTableId != id)
            {
                return Outcome<ClientRateDefaultView>.Invalid("rateTableId", table is null ? "required" : "inactive-table", "Choose an active Rate Table.");
            }
        }

        var beforeId = row?.RateTableId;
        if (beforeId == tableId)
        {
            return Outcome<ClientRateDefaultView>.Ok((await GetClientDefaultAsync(clientId, ct))!);
        }

        var codes = await db.RateTables.AsNoTracking().Where(t => t.Id == beforeId || t.Id == tableId).ToDictionaryAsync(t => t.Id, t => t.Code, ct);
        var now = clock.Now;
        if (tableId is null)
        {
            db.ClientRateDefaults.Remove(row!);
        }
        else if (row is null)
        {
            db.ClientRateDefaults.Add(ClientRateDefault.Create(clientId, tableId.Value, actor.Login, now));
        }
        else
        {
            row.Change(tableId.Value, actor.Login, now);
        }

        db.RateChanges.Add(RateChange.Record(RateSubject.ClientRateDefault, clientId, row is null ? RateChangeKind.Created : tableId is null ? RateChangeKind.Removed : RateChangeKind.Updated,
            null, RateTableService.Detail(("rateTable", beforeId is { } b ? codes.GetValueOrDefault(b) : null, tableId is { } a ? codes.GetValueOrDefault(a) : null)), actor.Login, now));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return Outcome<ClientRateDefaultView>.Conflict(); // another save of the same Client got there first
        }

        db.ChangeTracker.Clear();
        return Outcome<ClientRateDefaultView>.Ok((await GetClientDefaultAsync(clientId, ct))!);
    }

    /// <summary>
    /// A new Matter's first terms: its Client's default table from the opening month (both legacy systems copy it,
    /// <c>CasoCadastroFA.pas:747</c>). Nothing when the Client has no default or the Matter already has terms. Saved by the caller.
    /// </summary>
    public async Task AddDefaultTermsAsync(Guid matterId, Guid clientId, DateOnly openedOn, string user, CancellationToken ct)
    {
        if (await db.MatterRateTerms.AnyAsync(t => t.MatterId == matterId, ct)
            || await db.ClientRateDefaults.AsNoTracking().FirstOrDefaultAsync(d => d.ClientId == clientId, ct) is not { } clientDefault)
        {
            return;
        }

        var now = clock.Now;
        var terms = MatterRateTerms.Create(matterId, new(openedOn, clientDefault.RateTableId, HourlyTariff.None, null, true), user, now);
        db.MatterRateTerms.Add(terms);
        db.RateChanges.Add(RateChange.Record(RateSubject.MatterRateTerms, matterId, RateChangeKind.Created, terms.EffectiveFrom, "rateTable: → (client default)", user, now));
    }

    private static string?[] Describe(MatterRateTerms t, IReadOnlyDictionary<Guid, RateTable> tables) =>
    [
        Months.Text(t.EffectiveFrom),
        tables.GetValueOrDefault(t.RateTableId)?.Code ?? t.RateTableId.ToString(),
        t.HourlyTariff.ToString(),
        t.TariffAmount is { } amount ? RateTableService.Amount(amount) : null,
        RateTableService.Yes(t.InheritParentRules),
    ];

    private static readonly string[] FieldNames = ["effectiveFrom", "rateTable", "hourlyTariff", "tariffAmount", "inheritParentRules"];

    private static string? Merge(string?[]? before, string?[]? after) =>
        RateTableService.Detail([.. FieldNames.Select((f, i) => (f, before?[i], after?[i]))]);
}

/// <summary>One row of a Matter's terms as sent; <see cref="Id"/> and <see cref="Version"/> for rows already stored.</summary>
public sealed record MatterRateTermsInput(Guid? Id, int Version, DateOnly? EffectiveFrom, Guid? RateTableId, HourlyTariff? HourlyTariff, decimal? TariffAmount, bool? InheritParentRules)
{
    /// <summary>The row's data; an omitted inheritance flag keeps <paramref name="inheritWhenOmitted"/> (the stored value, or yes for a new row).</summary>
    public MatterRateTermsData ToData(bool inheritWhenOmitted) =>
        new(EffectiveFrom!.Value, RateTableId!.Value, HourlyTariff ?? Domain.HourlyTariff.None, TariffAmount, InheritParentRules ?? inheritWhenOmitted);
}

/// <summary>A Matter's terms with the tables they name, whether the Matter has a parent, and its Client's default table.</summary>
public sealed record MatterRateTermsView(
    Guid MatterId, bool HasParent, IReadOnlyList<MatterRateTerms> Rows, IReadOnlyDictionary<Guid, RateTable> Tables, Guid? ClientDefaultTableId);

public sealed record ClientRateDefaultView(Guid ClientId, int Version, RateTable? Table);
