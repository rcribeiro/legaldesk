using System.Globalization;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>
/// A Billing Arrangement's Fixed-fee Instalments (spec billing-arrangements.md §4.1; prebill-emission.md §3.4 step 5): list,
/// generate from the terms, add, change, delete and approve. Only pending instalments change (SISJURI
/// <c>CasoVencCondCobFA.pas:161-185</c>); one on a Pre-bill, billed or written off is locked. Every change is in the arrangement's
/// history.
/// </summary>
internal sealed class FixedFeeService(BillingDbContext db, BillingClock clock, IMatterDirectory matters)
{
    public const int MaxPageSize = 200;

    /// <summary>The arrangement's instalments by due date, keyset after (due date, id); null when the arrangement doesn't exist.</summary>
    public async Task<InstalmentPage?> ListAsync(Guid arrangementId, DateOnly? afterDue, int? afterNumber, int pageSize, CancellationToken ct)
    {
        if (!await db.Arrangements.AnyAsync(a => a.Id == arrangementId, ct))
        {
            return null;
        }

        var size = Math.Clamp(pageSize, 1, MaxPageSize);
        var query = db.Instalments.AsNoTracking().Where(i => i.ArrangementId == arrangementId);
        if (afterDue is { } due && afterNumber is { } number)
        {
            query = query.Where(i => i.DueDate > due || (i.DueDate == due && i.Number > number));
        }

        var rows = await query.OrderBy(i => i.DueDate).ThenBy(i => i.Number).Take(size + 1).ToListAsync(ct);
        var counts = await db.Instalments.AsNoTracking().Where(i => i.ArrangementId == arrangementId)
            .GroupBy(i => i.Status).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        var page = rows.Take(size).ToList();
        var found = await matters.GetAsync(page.Select(i => i.MatterId).Distinct().ToList(), ct);
        return new InstalmentPage(
            page.Select(i => InstalmentView.From(i, found.GetValueOrDefault(i.MatterId))).ToList(),
            rows.Count > size ? new InstalmentCursor(page[^1].DueDate, page[^1].Number) : null,
            Enum.GetValues<InstalmentStatus>().ToDictionary(s => s, s => counts.GetValueOrDefault(s)));
    }

    /// <summary>
    /// "Gerar parcelas": refused while the terms miss what generation needs or pending instalments exist (spec §4.1); the
    /// instalments go on <paramref name="matterId"/> (default: the arrangement's fees-covered Matter with the lowest number).
    /// </summary>
    /// <summary>
    /// What "Generate instalments" would create from the saved terms, with no change (owner decision 2026-12-02: SISJURI's rule, shown
    /// before it applies): the numbers, reference periods, due dates and values, or the same problems generating would answer.
    /// </summary>
    public async Task<Outcome<InstalmentPreview>> PreviewAsync(Guid arrangementId, Guid? matterId, CancellationToken ct)
    {
        var arrangement = await db.Arrangements.AsNoTracking().Include(a => a.Coverage).FirstOrDefaultAsync(a => a.Id == arrangementId, ct);
        if (arrangement is null)
        {
            return Outcome<InstalmentPreview>.Missing();
        }

        var (schedule, chosen, problem) = await ScheduleAsync(arrangement, matterId, ct);
        if (problem is not null)
        {
            return Outcome<InstalmentPreview>.Invalid([problem]);
        }

        var next = await NextNumberAsync(arrangementId, ct);
        var summary = (await matters.GetAsync([chosen], ct)).GetValueOrDefault(chosen);
        return Outcome<InstalmentPreview>.Ok(new InstalmentPreview(
            chosen, string.IsNullOrEmpty(summary?.Code) ? summary?.Number : summary.Code, arrangement.FixedFee.Currency!, arrangement.FixedFee.ReferenceEnd!.Value,
            [.. schedule.Select((d, i) => new InstalmentPreviewItem(next + i, d.ReferenceStart, d.ReferenceEnd, d.DueDate, d.BaseValue))]));
    }

    /// <summary>
    /// The one check generating and its preview share: complete terms, no pending instalment, a covered Matter, and at least one due
    /// date on or before the reference end; then the schedule.
    /// </summary>
    private async Task<(IReadOnlyList<InstalmentData> Schedule, Guid MatterId, FieldProblem? Problem)> ScheduleAsync(BillingArrangement arrangement, Guid? matterId, CancellationToken ct)
    {
        var missing = arrangement.FixedFee.MissingForInstalments();
        if (missing.Count > 0)
        {
            return ([], Guid.Empty, new("fixedFee", "fixed-fee-incomplete", "Fill in the fixed fee terms first: " + string.Join(", ", missing) + "."));
        }

        if (await db.Instalments.AnyAsync(i => i.ArrangementId == arrangement.Id && i.Status == InstalmentStatus.Pending, ct))
        {
            return ([], Guid.Empty, new("instalments", "pending-instalments", "This arrangement has pending instalments; delete them before generating again."));
        }

        var matter = await MatterForAsync(arrangement, matterId, ct);
        if (matter.Problem is { } problem)
        {
            return ([], Guid.Empty, problem);
        }

        var schedule = FixedFeeSchedule.Generate(arrangement.FixedFee, matter.Id);
        return schedule.Count == 0
            ? ([], Guid.Empty, new("fixedFee.referenceEnd", "no-instalments", "No due date falls on or before the reference end."))
            : (schedule, matter.Id, null);
    }

    public async Task<Outcome<InstalmentPage>> GenerateAsync(Guid arrangementId, int version, Guid? matterId, Actor actor, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.NextAsync(LockKey(arrangementId), ct); // one numbering of the arrangement's instalments at a time
        var arrangement = await db.Arrangements.Include(a => a.Coverage).FirstOrDefaultAsync(a => a.Id == arrangementId, ct);
        if (arrangement is null)
        {
            return Outcome<InstalmentPage>.Missing();
        }

        if (arrangement.Version != version)
        {
            return Outcome<InstalmentPage>.Conflict();
        }

        var (schedule, _, problem) = await ScheduleAsync(arrangement, matterId, ct);
        if (problem is not null)
        {
            return Outcome<InstalmentPage>.Invalid([problem]);
        }

        var next = await NextNumberAsync(arrangementId, ct);
        var now = clock.Now;
        foreach (var data in schedule)
        {
            db.Instalments.Add(FixedFeeInstalment.Create(arrangementId, next++, data, arrangement.FixedFee.Currency!, actor.Login, now));
        }

        arrangement.Touch(actor.Login, now);
        db.ArrangementChanges.Add(ArrangementChange.Record(arrangementId, ArrangementChangeKind.InstalmentsGenerated, null,
            string.Create(CultureInfo.InvariantCulture, $"instalments: {schedule.Count} from {schedule[0].DueDate:yyyy-MM-dd} to {schedule[^1].DueDate:yyyy-MM-dd}"), actor.Login, now));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // The arrangement changed since it was read (its version), or another generation won the race.
            return Outcome<InstalmentPage>.Conflict();
        }

        await transaction.CommitAsync(ct);
        return Outcome<InstalmentPage>.Ok((await ListAsync(arrangementId, null, null, MaxPageSize, ct))!);
    }

    public async Task<Outcome<InstalmentView>> AddAsync(Guid arrangementId, InstalmentData data, Actor actor, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.NextAsync(LockKey(arrangementId), ct); // the next number is read and used under the arrangement's lock
        var arrangement = await db.Arrangements.Include(a => a.Coverage).FirstOrDefaultAsync(a => a.Id == arrangementId, ct);
        if (arrangement is null)
        {
            return Outcome<InstalmentView>.Missing();
        }

        var problems = Validate(arrangement, data);
        var currency = arrangement.FixedFee.Currency;
        if (currency is null)
        {
            problems.Add(new("fixedFee.currency", "required", "Set the fixed fee's currency first."));
        }

        if (problems.Count > 0)
        {
            return Outcome<InstalmentView>.Invalid(problems);
        }

        var now = clock.Now;
        var instalment = FixedFeeInstalment.Create(arrangementId, await NextNumberAsync(arrangementId, ct), data, currency!, actor.Login, now);
        db.Instalments.Add(instalment);
        db.ArrangementChanges.Add(ArrangementChange.Record(arrangementId, ArrangementChangeKind.InstalmentAdded, null, Describe(instalment), actor.Login, now));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return Outcome<InstalmentView>.Conflict();
        }

        await transaction.CommitAsync(ct);
        return Outcome<InstalmentView>.Ok(await ViewAsync(instalment, ct));
    }

    /// <param name="amounts">Whether the User sees amounts (<c>billing.view-amounts</c>): without it the value sent is ignored and the stored
    /// one kept, since the screen showed none (as <see cref="BillingArrangementService.KeepAmounts"/> for the terms).</param>
    public async Task<Outcome<InstalmentView>> UpdateAsync(Guid arrangementId, Guid id, int version, InstalmentData data, Actor actor, CancellationToken ct, bool amounts = true)
    {
        var (arrangement, instalment, refused) = await LoadPendingAsync(arrangementId, id, version, ct);
        if (refused is not null)
        {
            return refused;
        }

        if (!amounts)
        {
            data = data with { BaseValue = instalment!.BaseValue };
        }

        var problems = Validate(arrangement!, data);
        if (problems.Count > 0)
        {
            return Outcome<InstalmentView>.Invalid(problems);
        }

        var before = Describe(instalment!);
        instalment!.Set(data, actor.Login, clock.Now);
        db.ArrangementChanges.Add(ArrangementChange.Record(arrangementId, ArrangementChangeKind.InstalmentChanged, null, $"{before} → {Describe(instalment)}", actor.Login, clock.Now));
        return await SaveAsync(instalment, ct);
    }

    public async Task<Outcome<InstalmentView>> ApproveAsync(Guid arrangementId, Guid id, int version, bool approved, Actor actor, CancellationToken ct)
    {
        var (_, instalment, refused) = await LoadPendingAsync(arrangementId, id, version, ct);
        if (refused is not null)
        {
            return refused;
        }

        instalment!.Approve(approved, actor.Login, clock.Now);
        db.ArrangementChanges.Add(ArrangementChange.Record(arrangementId, approved ? ArrangementChangeKind.InstalmentApproved : ArrangementChangeKind.InstalmentUnapproved,
            null, Describe(instalment), actor.Login, clock.Now));
        return await SaveAsync(instalment, ct);
    }

    public async Task<Outcome<InstalmentView>> DeleteAsync(Guid arrangementId, Guid id, int version, Actor actor, CancellationToken ct)
    {
        var (_, instalment, refused) = await LoadPendingAsync(arrangementId, id, version, ct);
        if (refused is not null)
        {
            return refused;
        }

        var view = await ViewAsync(instalment!, ct);
        db.Instalments.Remove(instalment!);
        db.ArrangementChanges.Add(ArrangementChange.Record(arrangementId, ArrangementChangeKind.InstalmentDeleted, null, Describe(instalment!), actor.Login, clock.Now));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<InstalmentView>.Conflict();
        }

        return Outcome<InstalmentView>.Ok(view);
    }

    private async Task<(BillingArrangement? Arrangement, FixedFeeInstalment? Instalment, Outcome<InstalmentView>? Refused)> LoadPendingAsync(
        Guid arrangementId, Guid id, int version, CancellationToken ct)
    {
        var instalment = await db.Instalments.FirstOrDefaultAsync(i => i.Id == id && i.ArrangementId == arrangementId, ct);
        var arrangement = instalment is null ? null : await db.Arrangements.Include(a => a.Coverage).FirstOrDefaultAsync(a => a.Id == arrangementId, ct);
        if (instalment is null || arrangement is null)
        {
            return (null, null, Outcome<InstalmentView>.Missing());
        }

        if (instalment.Locked)
        {
            return (null, null, Outcome<InstalmentView>.Invalid("status", "instalment-locked", $"This instalment is {instalment.Status}: it can no longer be changed or deleted."));
        }

        return instalment.Version != version ? (null, null, Outcome<InstalmentView>.Conflict()) : (arrangement, instalment, null);
    }

    private async Task<Outcome<InstalmentView>> SaveAsync(FixedFeeInstalment instalment, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<InstalmentView>.Conflict();
        }

        return Outcome<InstalmentView>.Ok(await ViewAsync(instalment, ct));
    }

    private static List<FieldProblem> Validate(BillingArrangement arrangement, InstalmentData data)
    {
        var problems = new List<FieldProblem>();
        if (!arrangement.Coverage.Any(c => c.MatterId == data.MatterId && c.ItemKind == ItemKind.Fees))
        {
            problems.Add(new("matterId", "matter-not-covered", "Choose a Matter whose fees this arrangement bills."));
        }

        if (data.ReferenceEnd < data.ReferenceStart)
        {
            problems.Add(new("referenceEnd", "before-reference-start", "The reference end can't be before its start."));
        }

        if (data.BaseValue <= 0 || decimal.Round(data.BaseValue, 2) != data.BaseValue)
        {
            problems.Add(new("baseValue", "invalid-value", "More than zero, with up to two decimals."));
        }

        if (data.Description is { } d && d.Trim().Length > FixedFeeTerms.DescriptionMaxLength)
        {
            problems.Add(new("description", "too-long", $"At most {FixedFeeTerms.DescriptionMaxLength} characters."));
        }

        if (data.ReviewNote is { } n && n.Trim().Length > FixedFeeInstalment.TextMaxLength)
        {
            problems.Add(new("reviewNote", "too-long", $"At most {FixedFeeInstalment.TextMaxLength} characters."));
        }

        return problems;
    }

    private async Task<(Guid Id, FieldProblem? Problem)> MatterForAsync(BillingArrangement arrangement, Guid? matterId, CancellationToken ct)
    {
        var covered = arrangement.Coverage.Where(c => c.ItemKind == ItemKind.Fees).Select(c => c.MatterId).Distinct().ToList();
        if (matterId is { } chosen)
        {
            return covered.Contains(chosen) ? (chosen, null) : (Guid.Empty, new("matterId", "matter-not-covered", "Choose a Matter whose fees this arrangement bills."));
        }

        if (covered.Count == 0)
        {
            return (Guid.Empty, new("matterId", "matter-not-covered", "The arrangement bills no Matter's fees yet."));
        }

        var found = await matters.GetAsync(covered, ct);
        return (covered.OrderBy(id => found.GetValueOrDefault(id)?.Number.PadLeft(10, '0')).ThenBy(id => id).First(), null);
    }

    /// <summary>The lock key of an arrangement's instalment numbering (a billing_counter row, held until the transaction ends).</summary>
    internal static string LockKey(Guid arrangementId) => $"instalments:{arrangementId}";

    private async Task<int> NextNumberAsync(Guid arrangementId, CancellationToken ct) =>
        (await db.Instalments.Where(i => i.ArrangementId == arrangementId).MaxAsync(i => (int?)i.Number, ct) ?? 0) + 1;

    private async Task<InstalmentView> ViewAsync(FixedFeeInstalment i, CancellationToken ct) =>
        InstalmentView.From(i, (await matters.GetAsync([i.MatterId], ct)).GetValueOrDefault(i.MatterId));

    private static string Describe(FixedFeeInstalment i) =>
        string.Create(CultureInfo.InvariantCulture,
            $"#{i.Number} due {i.DueDate:yyyy-MM-dd} {i.Currency} {i.BaseValue:0.00} ({i.ReferenceStart:yyyy-MM-dd}..{i.ReferenceEnd:yyyy-MM-dd}){(i.Approved ? " approved" : "")}");
}

public sealed record InstalmentView(
    Guid Id, int Version, int Number, Guid MatterId, string? MatterNumber, string? MatterTitle, DateOnly ReferenceStart, DateOnly ReferenceEnd, DateOnly DueDate,
    decimal? BaseValue, decimal? CorrectedValue, string Currency, string? Description, string? ReviewNote, InstalmentStatus Status, bool Approved,
    string? ApprovedBy, DateTimeOffset? ApprovedAt, bool Locked, string? LegacyId, string? MatterCode = null)
{
    /// <summary>Without <c>billing.view-amounts</c> the values are blank, as everywhere amounts show (prebill-emission.md §3.11).</summary>
    public InstalmentView WithoutAmounts() => this with { BaseValue = null, CorrectedValue = null };

    public static InstalmentView From(FixedFeeInstalment i, MatterSummary? m) => new(
        i.Id, i.Version, i.Number, i.MatterId, m?.Number, m?.Title, i.ReferenceStart, i.ReferenceEnd, i.DueDate, i.BaseValue, i.CorrectedValue, i.Currency,
        i.Description, i.ReviewNote, i.Status, i.Approved, i.ApprovedBy, i.ApprovedAt, i.Locked, i.LegacyId,
        string.IsNullOrEmpty(m?.Code) ? m?.Number : m.Code);
}

public sealed record InstalmentCursor(DateOnly DueDate, int Number);

/// <summary>The instalments "Generate instalments" would create (none when no due date falls on or before the reference end).</summary>
public sealed record InstalmentPreview(Guid MatterId, string? MatterCode, string Currency, DateOnly ReferenceEnd, IReadOnlyList<InstalmentPreviewItem> Items)
{
    /// <summary>Without <c>billing.view-amounts</c>: the schedule, no values.</summary>
    public InstalmentPreview WithoutAmounts() => this with { Items = [.. Items.Select(i => i with { Value = null })] };
}

public sealed record InstalmentPreviewItem(int Number, DateOnly ReferenceStart, DateOnly ReferenceEnd, DateOnly DueDate, decimal? Value);

public sealed record InstalmentPage(IReadOnlyList<InstalmentView> Items, InstalmentCursor? Next, IReadOnlyDictionary<InstalmentStatus, int> Counts)
{
    public InstalmentPage WithoutAmounts() => this with { Items = [.. Items.Select(i => i.WithoutAmounts())] };
}
