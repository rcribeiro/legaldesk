using System.Globalization;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>
/// Rate Rules (ADR-0039; docs/specs/rates-and-valuation.md, "Rate Rule"): dated adjustments of the hourly rate on a Rate Table, a
/// Client or a Matter. Read with <c>rates.view</c>, changed with <c>rates.edit</c>. Two rules with the same scope and target never
/// share a month, checked under the scope's lock; every change is a <see cref="RateChange"/> row.
/// </summary>
internal sealed class RateRuleService(
    BillingDbContext db, BillingClock clock, IClientDirectory clients, IMatterDirectory matters, ICategoryDirectory categories,
    IProfessionalDirectory professionals)
{
    public const decimal MaxAmount = RateTableService.MaxRate;

    /// <summary>The fields the Rate Rules list may be sorted and filtered by (docs/ux/list-parity.md).</summary>
    public static readonly ListFields<RateRule> Fields = new ListFields<RateRule>()
        .Enum("scopeKind", r => r.ScopeKind)
        .Reference("scopeId", r => r.ScopeId)
        .Enum("targetKind", r => r.TargetKind)
        .Reference("targetId", r => r.TargetId)
        .Enum("adjustment", r => r.Adjustment)
        .Code("currency", r => r.Currency)
        .Date("startMonth", r => r.StartMonth)
        .Date("endMonth", r => r.EndMonth)
        .ThenBy(r => r.Id)
        .SortByDefault("-startMonth");

    /// <summary>The lock a scope's rules are saved under, so two saves can't both pass the overlap check (ADR-0039 §7).</summary>
    public static string LockKey(RateScope scope, Guid scopeId) => $"rate-rules:{scope}:{scopeId:N}";

    public async Task<RateRulePage> ListAsync(RateRuleQuery q, ListCriteria<RateRule> criteria, CancellationToken ct)
    {
        var pageSize = Math.Clamp(q.PageSize, 1, 100);
        var page = Math.Max(q.Page, 1);
        var month = Months.Start(clock.Today);
        var query = Filtered(q, criteria);

        // Counts for the status tabs, with every other filter applied.
        var inForce = await query.CountAsync(r => r.StartMonth <= month && (r.EndMonth == null || r.EndMonth >= month), ct);
        var scheduled = await query.CountAsync(r => r.StartMonth > month, ct);
        var ended = await query.CountAsync(r => r.EndMonth < month, ct);
        query = WithStatus(query, q.Status, month);
        var total = await query.CountAsync(ct);

        // Keyset paging in the default order (newest start first, then id): `after` is the last row of the previous page
        // (ADR-0048: never OFFSET over a whole table). Other orders page by number, for the screens' first pages.
        var byDefault = criteria.Sort.Count == 0 || criteria.Sort is [{ Field.Name: "startMonth", Descending: true }];
        List<RateRule> rows;
        if (byDefault && Cursor(q.After) is { } c)
        {
            rows = await query.Where(r => r.StartMonth < c.Start || (r.StartMonth == c.Start && r.Id.CompareTo(c.Id) > 0))
                .OrderByDescending(r => r.StartMonth).ThenBy(r => r.Id).Take(pageSize).ToListAsync(ct);
        }
        else
        {
            rows = await criteria.Order(query, db.Database).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        }

        var next = byDefault && rows.Count == pageSize ? $"{rows[^1].StartMonth:yyyy-MM-dd}_{rows[^1].Id:N}" : null;
        return new(await DescribeAsync(rows, ct), total, page, pageSize, new(inForce, scheduled, ended, inForce + scheduled + ended), next);
    }

    /// <summary>Every rule the list shows with these filters, in its order, as a CSV export (one ordered query, ADR-0048 §5).</summary>
    public async Task<ListExport> ExportAsync(RateRuleQuery q, ListCriteria<RateRule> criteria, CancellationToken ct)
    {
        var query = WithStatus(Filtered(q, criteria), q.Status, Months.Start(clock.Today));
        // Tables are a few dozen: read before the rows, since the reader holds this context's connection.
        var tables = await db.RateTables.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Code, ct);
        var ordered = criteria.Order(query, db.Database);
        return ListExport.Of(await query.CountAsync(ct), () => ListPages.DescribeAsync<RateRule, RateRuleView>(
            ListSnapshot.ReadAsync(db.Database, ordered.AsAsyncEnumerable, ct),
            async (page, t) => await DescribeAsync(page, t, tables), cancellationToken: ct), [
            ("scope_kind", r => r.Rule.ScopeKind.ToString()), ("scope", r => r.Scope.Code), ("target_kind", r => r.Rule.TargetKind.ToString()),
            ("target", r => r.Target.Code), ("adjustment", r => r.Rule.Adjustment.ToString()), ("amount", r => r.Rule.Amount),
            ("percent", r => r.Rule.Percent), ("currency", r => r.Rule.Currency), ("combine", r => r.Rule.Combine?.ToString()),
            ("invoice_category", r => r.InvoiceCategory?.Code), ("start", r => Months.Text(r.Rule.StartMonth)),
            ("end", r => r.Rule.EndMonth is { } e ? Months.Text(e) : null), ("note", r => r.Rule.Note)]);
    }

    public async Task<RateRuleView?> GetAsync(Guid id, CancellationToken ct) =>
        await db.RateRules.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct) is { } rule ? (await DescribeAsync([rule], ct))[0] : null;

    public async Task<IReadOnlyList<RateChange>> HistoryAsync(Guid id, CancellationToken ct) =>
        await db.RateChanges.AsNoTracking().Where(c => c.Subject == RateSubject.RateRule && c.SubjectId == id)
            .OrderByDescending(c => c.ChangedAt).ThenByDescending(c => c.Id).Take(500).ToListAsync(ct);

    /// <summary>
    /// The rules that can apply to a Matter, with where each comes from: its own, its ancestors' (when it inherits), its Client's and
    /// those of the tables its terms use. For the Matter's "Honorários" card; the engine decides which apply to each month.
    /// </summary>
    public async Task<IReadOnlyList<RateRuleView>?> ForMatterAsync(Guid matterId, CancellationToken ct)
    {
        if ((await matters.GetAsync([matterId], ct)).GetValueOrDefault(matterId) is not { } matter)
        {
            return null;
        }

        // Each level decides for itself, by its terms in force this month (ADR-0039 §2): the Matter whether it takes its parent's
        // rules, the parent whether it takes the grandparent's, and so on.
        var month = Months.Start(clock.Today);
        var chain = new List<Guid> { matterId };
        var current = matter;
        while (current.ParentMatterId is { } p && !chain.Contains(p) && chain.Count < 20 && await InheritsAsync(current.Id, month, ct))
        {
            chain.Add(p);
            if ((await matters.GetAsync([p], ct)).GetValueOrDefault(p) is not { } parent)
            {
                break;
            }

            current = parent;
        }

        var tableIds = await db.MatterRateTerms.AsNoTracking().Where(t => t.MatterId == matterId).Select(t => t.RateTableId).Distinct().ToListAsync(ct);
        var rules = await db.RateRules.AsNoTracking().Where(r =>
                (r.ScopeKind == RateScope.Matter && chain.Contains(r.ScopeId))
                || (r.ScopeKind == RateScope.Client && r.ScopeId == matter.ClientId)
                || (r.ScopeKind == RateScope.RateTable && tableIds.Contains(r.ScopeId)))
            .ToListAsync(ct);

        // In evaluation order (the enums are stored as text, so the database would sort them alphabetically).
        return await DescribeAsync([.. rules.OrderBy(r => r.ScopeKind).ThenBy(r => r.ScopeKind == RateScope.Matter ? chain.Count - chain.IndexOf(r.ScopeId) : 0)
            .ThenBy(r => r.TargetKind).ThenByDescending(r => r.StartMonth)], ct);
    }

    /// <summary>Whether a Matter takes its parent's rules in a month: its terms in force then say so (yes when it has none yet).</summary>
    private async Task<bool> InheritsAsync(Guid matterId, DateOnly month, CancellationToken ct) =>
        await db.MatterRateTerms.AsNoTracking().Where(t => t.MatterId == matterId && t.EffectiveFrom <= month).OrderByDescending(t => t.EffectiveFrom)
            .Select(t => (bool?)t.InheritParentRules).FirstOrDefaultAsync(ct) ?? true;

    public async Task<Outcome<RateRuleView>> CreateAsync(RateRuleData data, Actor actor, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var problems = await ValidateAsync(data, null, ct);
        if (problems.Count > 0)
        {
            return Outcome<RateRuleView>.Invalid(problems);
        }

        var currency = data.Currency ?? await DefaultCurrencyAsync(data, ct);
        if (currency is null && data.Adjustment is RateAdjustment.Fixed or RateAdjustment.AddAmount)
        {
            return Outcome<RateRuleView>.Invalid("currency", "currency-required", "The scope has no Rate Table yet: type the amount's currency.");
        }

        var rule = RateRule.Create(data with { Currency = currency }, actor.Login, clock.Now);
        db.RateRules.Add(rule);
        db.RateChanges.Add(RateChange.Record(RateSubject.RateRule, rule.Id, RateChangeKind.Created, rule.StartMonth, Describe(null, rule), actor.Login, clock.Now));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Outcome<RateRuleView>.Ok((await DescribeAsync([rule], ct))[0]);
    }

    public async Task<Outcome<RateRuleView>> UpdateAsync(Guid id, int version, RateRuleData data, Actor actor, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var rule = await db.RateRules.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (rule is null)
        {
            return Outcome<RateRuleView>.Missing();
        }

        if (rule.Version != version)
        {
            return Outcome<RateRuleView>.Conflict();
        }

        // Both scopes' locks when a rule moves, in a fixed order, so two moves in opposite directions never wait on each other.
        foreach (var key in new[] { LockKey(rule.ScopeKind, rule.ScopeId), LockKey(data.ScopeKind, data.ScopeId) }.Distinct().Order(StringComparer.Ordinal))
        {
            await db.NextAsync(key, ct);
        }

        var problems = await ValidateAsync(data, rule, ct, locked: true);
        if (problems.Count > 0)
        {
            return Outcome<RateRuleView>.Invalid(problems);
        }

        var currency = data.Currency ?? rule.Currency ?? await DefaultCurrencyAsync(data, ct);
        if (currency is null && data.Adjustment is RateAdjustment.Fixed or RateAdjustment.AddAmount)
        {
            return Outcome<RateRuleView>.Invalid("currency", "currency-required", "The scope has no Rate Table yet: type the amount's currency.");
        }

        var before = Snapshot(rule);
        rule.Update(data with { Currency = currency }, actor.Login, clock.Now);
        var detail = Describe(before, rule);
        if (detail is null)
        {
            return Outcome<RateRuleView>.Ok((await DescribeAsync([rule], ct))[0]); // unchanged: no history, no version
        }

        db.RateChanges.Add(RateChange.Record(RateSubject.RateRule, rule.Id, RateChangeKind.Updated, rule.StartMonth, detail, actor.Login, clock.Now));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<RateRuleView>.Conflict();
        }

        await transaction.CommitAsync(ct);
        return Outcome<RateRuleView>.Ok((await DescribeAsync([rule], ct))[0]);
    }

    /// <summary>
    /// Deletes a rule that hasn't started yet. One in force or ended may have valued billed time, so it is ended instead (the spec:
    /// "delete only a rule that never applied to a billed entry; otherwise end it"; until valuations are stored, a started rule is
    /// treated as one that may have).
    /// </summary>
    public async Task<Outcome<bool>> DeleteAsync(Guid id, int version, Actor actor, CancellationToken ct)
    {
        var rule = await db.RateRules.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (rule is null)
        {
            return Outcome<bool>.Missing();
        }

        if (rule.Version != version)
        {
            return Outcome<bool>.Conflict();
        }

        if (rule.StartMonth <= Months.Start(clock.Today))
        {
            return Outcome<bool>.Invalid("id", "rule-in-use", "This rule has already applied to time; end it instead.");
        }

        db.RateRules.Remove(rule);
        db.RateChanges.Add(RateChange.Record(RateSubject.RateRule, rule.Id, RateChangeKind.Removed, rule.StartMonth, Describe(Snapshot(rule), null), actor.Login, clock.Now));
        await db.SaveChangesAsync(ct);
        return Outcome<bool>.Ok(true);
    }

    private static (DateOnly Start, Guid Id)? Cursor(string? after) =>
        after?.Split('_') is [var d, var id] && DateOnly.TryParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start)
            && Guid.TryParseExact(id, "N", out var guid)
            ? (start, guid)
            : null;

    private IQueryable<RateRule> Filtered(RateRuleQuery q, ListCriteria<RateRule> criteria)
    {
        var query = db.RateRules.AsNoTracking();
        if (q.ScopeKind is { } scopeKind)
        {
            query = query.Where(r => r.ScopeKind == scopeKind);
        }

        if (q.ScopeId is { } scopeId)
        {
            query = query.Where(r => r.ScopeId == scopeId);
        }

        if (q.TargetId is { } targetId)
        {
            query = query.Where(r => r.TargetId == targetId);
        }

        if (q.Month is { } month)
        {
            var m = Months.Start(month);
            query = query.Where(r => r.StartMonth <= m && (r.EndMonth == null || r.EndMonth >= m));
        }

        return criteria.Filter(query);
    }

    private static IQueryable<RateRule> WithStatus(IQueryable<RateRule> query, RateRuleStatus? status, DateOnly month) => status switch
    {
        RateRuleStatus.InForce => query.Where(r => r.StartMonth <= month && (r.EndMonth == null || r.EndMonth >= month)),
        RateRuleStatus.Scheduled => query.Where(r => r.StartMonth > month),
        RateRuleStatus.Ended => query.Where(r => r.EndMonth < month),
        _ => query,
    };

    private async Task<List<FieldProblem>> ValidateAsync(RateRuleData data, RateRule? existing, CancellationToken ct, bool locked = false)
    {
        var problems = new List<FieldProblem>();
        if (!Enum.IsDefined(data.ScopeKind))
        {
            problems.Add(new("scopeKind", "invalid-scope", "Choose a Rate Table, a Client or a Matter."));
            return problems;
        }

        if (!Enum.IsDefined(data.TargetKind))
        {
            problems.Add(new("targetKind", "invalid-target", "Choose a Category or a Professional."));
            return problems;
        }

        // The scope's lock first: the overlap check below must see every committed rule of this scope.
        if (!locked)
        {
            await db.NextAsync(LockKey(data.ScopeKind, data.ScopeId), ct);
        }
        var start = Months.Start(data.StartMonth);
        var editing = existing is not null;
        var scopeOk = data.ScopeKind switch
        {
            RateScope.RateTable => await db.RateTables.AnyAsync(t => t.Id == data.ScopeId && (t.Active || editing), ct),
            RateScope.Client => (await clients.GetAsync([data.ScopeId], ct)).ContainsKey(data.ScopeId),
            _ => (await matters.GetAsync([data.ScopeId], ct)).GetValueOrDefault(data.ScopeId) is { } m && (!m.Closed || editing),
        };
        if (!scopeOk)
        {
            problems.Add(new("scopeId", "scope-not-found", "Choose an active Rate Table, a Client or an open Matter."));
        }

        if (data.ScopeKind == RateScope.RateTable && data.TargetKind != RateTarget.Professional)
        {
            problems.Add(new("targetKind", "table-rule-needs-professional", "On a Rate Table a rule sets a Professional's rate; a Category's rate is the table itself."));
        }

        var known = (await categories.ListAsync(ct)).ToDictionary(c => c.Id);
        if (data.TargetKind == RateTarget.Category && !known.ContainsKey(data.TargetId))
        {
            problems.Add(new("targetId", "unknown-category", "Choose one of the Tenant's Categories."));
        }
        else if (data.TargetKind == RateTarget.Professional)
        {
            var end = start.AddMonths(1).AddDays(-1);
            var found = await professionals.GetAsync([data.TargetId], end, ct);
            var early = found.ContainsKey(data.TargetId) ? found : await professionals.GetAsync([data.TargetId], start, ct);
            if (!found.ContainsKey(data.TargetId))
            {
                problems.Add(new("targetId", "unknown-professional", "Choose a Professional."));
            }
            else if (existing is null && !found[data.TargetId].Active && !early[data.TargetId].Active)
            {
                problems.Add(new("targetId", "professional-not-active", "This Professional didn't work for the firm in the start month."));
            }
        }

        switch (data.Adjustment)
        {
            case RateAdjustment.Fixed:
                if (data.Amount is not { } fixedRate)
                {
                    problems.Add(new("amount", "required", "Type the hourly rate."));
                }
                else if (fixedRate < 0 || fixedRate > MaxAmount || decimal.Round(fixedRate, 4) != fixedRate)
                {
                    problems.Add(new("amount", "invalid-rate", "A rate is zero or more, with at most 4 decimal places."));
                }

                break;
            case RateAdjustment.AddAmount:
                if (data.Amount is not { } add)
                {
                    problems.Add(new("amount", "required", "Type the amount to add (negative to subtract)."));
                }
                else if (Math.Abs(add) > MaxAmount || decimal.Round(add, 4) != add)
                {
                    problems.Add(new("amount", "invalid-amount", "At most 4 decimal places."));
                }

                break;
            case RateAdjustment.AddPercent:
                if (data.Percent is not { } percent)
                {
                    problems.Add(new("percent", "required", "Type the percentage to add (negative to subtract)."));
                }
                else if (percent < -100 || percent > 10_000 || decimal.Round(percent, 4) != percent)
                {
                    problems.Add(new("percent", "invalid-percent", "From −100 to 10,000, with at most 4 decimal places."));
                }

                break;
            case RateAdjustment.UseCategoryRate:
                if (data.TargetKind != RateTarget.Professional)
                {
                    problems.Add(new("adjustment", "category-rate-needs-professional", "\"Use the Category rate\" applies to a Professional only."));
                }

                break;
            default:
                problems.Add(new("adjustment", "invalid-adjustment", "Choose fixed rate, add an amount, add a percentage or use the Category rate."));
                break;
        }

        if (data.Currency is { } currency && (currency.Trim().Length != 3 || !currency.Trim().All(char.IsAsciiLetter)))
        {
            problems.Add(new("currency", "invalid-currency", "Use the currency's three-letter code, for example BRL or USD."));
        }

        if (data.Combine is { } combine && !Enum.IsDefined(combine))
        {
            problems.Add(new("combine", "invalid-combine", "Choose stack or replace."));
        }

        if (data.InvoiceCategoryId is { } invoiceCategory && (data.TargetKind != RateTarget.Professional || !known.ContainsKey(invoiceCategory)))
        {
            problems.Add(new("invoiceCategoryId", "invalid-invoice-category", "Only a Professional rule may name a Category to print, and it must be one of the Tenant's."));
        }

        if (data.EndMonth is { } endMonth && Months.Start(endMonth) < start)
        {
            problems.Add(new("endMonth", "end-before-start", "The last month can't come before the first."));
        }

        if (data.Note is { } note && note.Trim().Length > RateRule.NoteMaxLength)
        {
            problems.Add(new("note", "too-long", $"At most {RateRule.NoteMaxLength} characters."));
        }

        if (problems.Count == 0)
        {
            var exceptId = existing?.Id;
            var end = data.EndMonth is { } e ? Months.Start(e) : DateOnly.MaxValue;
            var clash = await db.RateRules.AsNoTracking()
                .Where(r => r.Id != exceptId && r.ScopeKind == data.ScopeKind && r.ScopeId == data.ScopeId && r.TargetKind == data.TargetKind && r.TargetId == data.TargetId)
                .Where(r => r.StartMonth <= end && (r.EndMonth == null || r.EndMonth >= start))
                .OrderBy(r => r.StartMonth).FirstOrDefaultAsync(ct);
            if (clash is not null)
            {
                problems.Add(new("startMonth", "rule-overlap",
                    $"Another rule for the same scope and target applies from {Months.Text(clash.StartMonth)}{(clash.EndMonth is { } ce ? " to " + Months.Text(ce) : "")}; end it first."));
            }
        }

        return problems;
    }

    /// <summary>The scope's table currency, when it has one: the table itself, the Matter's terms of the start month, the Client's default; null otherwise (never a guess).</summary>
    private async Task<string?> DefaultCurrencyAsync(RateRuleData data, CancellationToken ct)
    {
        Guid? tableId = data.ScopeKind switch
        {
            RateScope.RateTable => data.ScopeId,
            RateScope.Matter => await db.MatterRateTerms.AsNoTracking().Where(t => t.MatterId == data.ScopeId && t.EffectiveFrom <= Months.Start(data.StartMonth))
                .OrderByDescending(t => t.EffectiveFrom).Select(t => (Guid?)t.RateTableId).FirstOrDefaultAsync(ct),
            _ => await db.ClientRateDefaults.AsNoTracking().Where(d => d.ClientId == data.ScopeId).Select(d => (Guid?)d.RateTableId).FirstOrDefaultAsync(ct),
        };
        return tableId is { } id ? await db.RateTables.AsNoTracking().Where(t => t.Id == id).Select(t => t.Currency).FirstOrDefaultAsync(ct) : null;
    }

    private Task<IReadOnlyList<RateRuleView>> DescribeAsync(IReadOnlyList<RateRule> rules, CancellationToken ct) => DescribeAsync(rules, ct, null);

    private async Task<IReadOnlyList<RateRuleView>> DescribeAsync(
        IReadOnlyList<RateRule> rules, CancellationToken ct, IReadOnlyDictionary<Guid, string>? tableCodes)
    {
        var tableIds = rules.Where(r => r.ScopeKind == RateScope.RateTable).Select(r => r.ScopeId).Distinct().ToList();
        var tables = tableCodes ?? await db.RateTables.AsNoTracking().Where(t => tableIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Code, ct);
        var tableNames = tableCodes is null
            ? await db.RateTables.AsNoTracking().Where(t => tableIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Name, ct)
            : [];
        var clientInfo = await clients.GetAsync([.. rules.Where(r => r.ScopeKind == RateScope.Client).Select(r => r.ScopeId).Distinct()], ct);
        var matterInfo = await matters.GetAsync([.. rules.Where(r => r.ScopeKind == RateScope.Matter).Select(r => r.ScopeId).Distinct()], ct);
        var cats = (await categories.ListAsync(ct)).ToDictionary(c => c.Id);
        var people = await professionals.GetAsync([.. rules.Where(r => r.TargetKind == RateTarget.Professional).Select(r => r.TargetId).Distinct()], clock.Today, ct);
        var month = Months.Start(clock.Today);
        return [.. rules.Select(r =>
        {
            var scope = r.ScopeKind switch
            {
                RateScope.RateTable => new RateRef(r.ScopeId, tables.GetValueOrDefault(r.ScopeId) ?? "?", tableNames.GetValueOrDefault(r.ScopeId) ?? ""),
                RateScope.Client => clientInfo.GetValueOrDefault(r.ScopeId) is { } c ? new RateRef(c.Id, c.Code, c.Name) : new RateRef(r.ScopeId, "?", ""),
                _ => matterInfo.GetValueOrDefault(r.ScopeId) is { } m ? new RateRef(m.Id, string.IsNullOrEmpty(m.Code) ? $"{m.ClientCode}/{m.Number}" : m.Code, m.Title) : new RateRef(r.ScopeId, "?", ""),
            };
            var target = r.TargetKind == RateTarget.Category
                ? cats.GetValueOrDefault(r.TargetId) is { } cat ? new RateRef(cat.Id, cat.Code, cat.Name) : new RateRef(r.TargetId, "?", "")
                : people.GetValueOrDefault(r.TargetId) is { } p ? new RateRef(p.Id, p.Initials, p.Name) : new RateRef(r.TargetId, "?", "");
            var invoice = r.InvoiceCategoryId is { } ic && cats.GetValueOrDefault(ic) is { } icat ? new RateRef(icat.Id, icat.Code, icat.Name) : null;
            var status = r.StartMonth > month ? RateRuleStatus.Scheduled : r.EndMonth < month ? RateRuleStatus.Ended : RateRuleStatus.InForce;
            return new RateRuleView(r, scope, target, invoice, status);
        })];
    }

    private static string?[] Snapshot(RateRule r) =>
    [
        r.ScopeKind.ToString(), r.ScopeId.ToString(), r.TargetKind.ToString(), r.TargetId.ToString(), r.Adjustment.ToString(),
        r.Amount is { } a ? RateTableService.Amount(a) : null, r.Percent?.ToString("0.####", CultureInfo.InvariantCulture), r.Currency,
        r.Combine?.ToString(), r.InvoiceCategoryId?.ToString(), Months.Text(r.StartMonth), r.EndMonth is { } e ? Months.Text(e) : null, r.Note,
    ];

    private static readonly string[] FieldNames =
        ["scopeKind", "scope", "targetKind", "target", "adjustment", "amount", "percent", "currency", "combine", "invoiceCategory", "startMonth", "endMonth", "note"];

    private static string? Describe(string?[]? before, RateRule? after)
    {
        var now = after is null ? null : Snapshot(after);
        return RateTableService.Detail([.. FieldNames.Select((f, i) => (f, before?[i], now?[i]))]);
    }
}

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<RateRuleStatus>))]
public enum RateRuleStatus
{
    InForce,
    Scheduled,
    Ended,
}

public sealed record RateRuleQuery(
    RateScope? ScopeKind, Guid? ScopeId, Guid? TargetId, DateOnly? Month, RateRuleStatus? Status, int Page, int PageSize, string? After = null);

public sealed record RateRef(Guid Id, string Code, string Name);

/// <summary>A rule with the names of what it points to, and its status this month.</summary>
public sealed record RateRuleView(RateRule Rule, RateRef Scope, RateRef Target, RateRef? InvoiceCategory, RateRuleStatus Status);

public sealed record RateRuleCounts(int InForce, int Scheduled, int Ended, int All);

/// <summary>A page of rules; <paramref name="Next"/> is the cursor of the next page in the default order (null on the last one or another order).</summary>
public sealed record RateRulePage(IReadOnlyList<RateRuleView> Items, int Total, int Page, int PageSize, RateRuleCounts Counts, string? Next = null);
