using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// Code Sets and their E-billing Codes (ADR-0037 §1, docs/specs/ebilling.md). Any User reads them (the pickers need them);
/// changes need <c>ebilling.manage</c>. A set's active codes are cached per Tenant for 60 s and forgotten on a change here.
/// </summary>
internal sealed class EbillingCodeSetService(TimeExpenseDbContext db, TimeExpenseClock clock, IMemoryCache cache, ITenantContext tenant)
{
    private static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(60);

    public async Task<IReadOnlyList<CodeSetSummary>> ListAsync(bool? active, CancellationToken ct)
    {
        var query = db.EbillingCodeSets.AsNoTracking();
        if (active is { } a)
        {
            query = query.Where(s => s.Active == a);
        }

        var counts = await db.EbillingCodes.AsNoTracking().GroupBy(c => c.CodeSetId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        return (await query.OrderBy(s => s.Key).ToListAsync(ct))
            .Select(s => CodeSetSummary.From(s, counts.GetValueOrDefault(s.Id))).ToList();
    }

    public async Task<CodeSetDetail?> GetAsync(Guid id, CancellationToken ct)
    {
        var set = await db.EbillingCodeSets.AsNoTracking().Include(s => s.Codes).FirstOrDefaultAsync(s => s.Id == id, ct);
        return set is null ? null : CodeSetDetail.From(set);
    }

    /// <summary>The official sets, each with the Tenant's sets already activated from it.</summary>
    public async Task<IReadOnlyList<SeedSetView>> SeedSetsAsync(CancellationToken ct)
    {
        var activated = await db.EbillingCodeSets.AsNoTracking().Where(s => s.SeedKey != null).Select(s => new { s.SeedKey, s.Id, s.Key }).ToListAsync(ct);
        return EbillingSeedSets.All.Select(seed => new SeedSetView(
            seed.Key, seed.Name, seed.Description, seed.Source, seed.Version, seed.Notice,
            seed.Codes.Count(c => c.Type == EbillingCodeType.Phase), seed.Codes.Count(c => c.Type == EbillingCodeType.Task),
            seed.Codes.Count(c => c.Type == EbillingCodeType.Activity), seed.Codes.Count(c => c.Type == EbillingCodeType.Expense),
            activated.Where(a => a.SeedKey == seed.Key).Select(a => new CodeSetKeyRef(a.Id, a.Key)).ToList())).ToList();
    }

    /// <summary>
    /// Copies an official set into the Tenant's Code Sets (ADR-0037 §1). Activating it again makes another set (key with a
    /// suffix), so an activated copy never changes under the Tenant.
    /// </summary>
    public async Task<Outcome<CodeSetDetail>> ActivateSeedAsync(string seedKey, Actor actor, CancellationToken ct)
    {
        if (EbillingSeedSets.Find(seedKey) is not { } seed)
        {
            return Outcome<CodeSetDetail>.Missing();
        }

        var keys = await db.EbillingCodeSets.AsNoTracking().Select(s => s.Key).ToListAsync(ct);
        var key = seed.Key;
        for (var n = 2; keys.Contains(key, StringComparer.OrdinalIgnoreCase); n++)
        {
            key = $"{seed.Key}-{n}";
        }

        var set = EbillingCodeSet.FromSeed(seed, key, actor.Login, clock.Now);
        db.EbillingCodeSets.Add(set);
        return await AddAsync(set, ct);
    }

    public async Task<Outcome<CodeSetDetail>> CreateAsync(CodeSetInput input, Actor actor, CancellationToken ct)
    {
        var problems = ValidateSet(input.Name, input.Description);
        var key = input.Key?.Trim().ToUpperInvariant() ?? "";
        if (key.Length == 0)
        {
            problems.Add(new("key", "required", "Enter the set's key."));
        }
        else if (key.Length > EbillingCodeSet.KeyMaxLength || key.Any(char.IsWhiteSpace))
        {
            problems.Add(new("key", "invalid-key", $"At most {EbillingCodeSet.KeyMaxLength} characters, without spaces."));
        }
        else if (await db.EbillingCodeSets.AnyAsync(s => s.Key == key, ct))
        {
            problems.Add(new("key", "duplicate-key", "Another Code Set already has this key."));
        }

        if (problems.Count > 0)
        {
            return Outcome<CodeSetDetail>.Invalid(problems);
        }

        var set = EbillingCodeSet.Create(key, input.Name!, input.Description, actor.Login, clock.Now);
        db.EbillingCodeSets.Add(set);
        return await AddAsync(set, ct);
    }

    /// <summary>Saves a new set; another User saving the same key at the same instant gets <c>duplicate-key</c>, as when it existed.</summary>
    private async Task<Outcome<CodeSetDetail>> AddAsync(EbillingCodeSet set, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            if (await db.EbillingCodeSets.AsNoTracking().AnyAsync(s => s.Key == set.Key, ct))
            {
                return Outcome<CodeSetDetail>.Invalid("key", "duplicate-key", "Another Code Set already has this key.");
            }

            throw;
        }

        return Outcome<CodeSetDetail>.Ok(CodeSetDetail.From(set));
    }

    /// <summary>Renames, describes, deactivates or reactivates a set. Its key never changes: it is copied onto entries.</summary>
    public async Task<Outcome<CodeSetDetail>> UpdateAsync(Guid id, int version, CodeSetInput input, Actor actor, CancellationToken ct)
    {
        var set = await db.EbillingCodeSets.Include(s => s.Codes).FirstOrDefaultAsync(s => s.Id == id, ct);
        if (set is null)
        {
            return Outcome<CodeSetDetail>.Missing();
        }

        if (set.Version != version)
        {
            return Outcome<CodeSetDetail>.Conflict();
        }

        var problems = ValidateSet(input.Name, input.Description);
        if (input.Key is { } key && !string.Equals(key.Trim(), set.Key, StringComparison.OrdinalIgnoreCase))
        {
            problems.Add(new("key", "key-immutable", "A Code Set's key can't change: it is copied onto time entries."));
        }

        if (problems.Count > 0)
        {
            return Outcome<CodeSetDetail>.Invalid(problems);
        }

        set.Update(input.Name!, input.Description, input.Active ?? set.Active, actor.Login, clock.Now);
        return await SaveAsync(set, ct);
    }

    public async Task<Outcome<CodeSetDetail>> AddCodeAsync(Guid setId, int version, CodeInput input, Actor actor, CancellationToken ct)
    {
        var set = await db.EbillingCodeSets.Include(s => s.Codes).FirstOrDefaultAsync(s => s.Id == setId, ct);
        if (set is null)
        {
            return Outcome<CodeSetDetail>.Missing();
        }

        if (set.Version != version)
        {
            return Outcome<CodeSetDetail>.Conflict();
        }

        var problems = new List<FieldProblem>();
        var code = EbillingCode.Normalize(input.Code ?? "");
        if (input.Type is not { } type)
        {
            problems.Add(new("type", "required", "Choose the code's type."));
            type = default;
        }

        if (code.Length == 0)
        {
            problems.Add(new("code", "required", "Enter the code."));
        }
        else if (code.Length > EbillingCode.CodeMaxLength || code.Any(char.IsWhiteSpace))
        {
            problems.Add(new("code", "invalid-code", $"At most {EbillingCode.CodeMaxLength} characters, without spaces (LEDES limit)."));
        }
        else if (input.Type is not null && set.Codes.Any(c => c.Type == type && c.Code == code))
        {
            problems.Add(new("code", "duplicate-ebilling-code", "This set already has this code."));
        }

        ValidateName(input.Name, problems);
        Guid? phaseId = null;
        var phase = string.IsNullOrWhiteSpace(input.Phase) ? null : EbillingCode.Normalize(input.Phase);
        var setHasPhases = set.Codes.Any(c => c.Type == EbillingCodeType.Phase);
        if (input.Type == EbillingCodeType.Task && phase is not null)
        {
            phaseId = set.Codes.FirstOrDefault(c => c.Type == EbillingCodeType.Phase && c.Code == phase && c.Active)?.Id;
            if (phaseId is null)
            {
                problems.Add(new("phase", "ebilling-code-unknown", "This set has no such active phase."));
            }
        }
        else if (input.Type == EbillingCodeType.Task && setHasPhases)
        {
            problems.Add(new("phase", "required", "This set has phases: choose the task's phase."));
        }
        else if (input.Type != EbillingCodeType.Task && phase is not null)
        {
            problems.Add(new("phase", "phase-only-for-tasks", "Only a task has a phase."));
        }

        if (set.Codes.Count >= EbillingCodeSet.MaxCodes)
        {
            problems.Add(new("code", "code-set-full", $"A Code Set holds at most {EbillingCodeSet.MaxCodes} codes."));
        }

        if (problems.Count > 0)
        {
            return Outcome<CodeSetDetail>.Invalid(problems);
        }

        db.EbillingCodes.Add(set.AddCode(type, code, input.Name!, phaseId, actor.Login, clock.Now));
        return await SaveAsync(set, ct);
    }

    /// <summary>Renames, deactivates or reactivates a code. Its type, text and phase never change (entries hold the text).</summary>
    public async Task<Outcome<CodeSetDetail>> UpdateCodeAsync(Guid setId, Guid codeId, int version, CodeInput input, Actor actor, CancellationToken ct)
    {
        var set = await db.EbillingCodeSets.Include(s => s.Codes).FirstOrDefaultAsync(s => s.Id == setId, ct);
        var code = set?.Codes.FirstOrDefault(c => c.Id == codeId);
        if (set is null || code is null)
        {
            return Outcome<CodeSetDetail>.Missing();
        }

        if (set.Version != version)
        {
            return Outcome<CodeSetDetail>.Conflict();
        }

        var problems = new List<FieldProblem>();
        ValidateName(input.Name, problems);
        var active = input.Active ?? code.Active;

        // A phase and its tasks stay consistent: a phase with active tasks isn't deactivated (deactivate its tasks first), and a
        // task of an inactive phase isn't reactivated. So the pickers and the save's check never see a task without its phase.
        if (code.Type == EbillingCodeType.Phase && code.Active && !active
            && set.Codes.FirstOrDefault(c => c.Type == EbillingCodeType.Task && c.PhaseId == code.Id && c.Active) is { } task)
        {
            problems.Add(new("active", "phase-has-active-tasks", $"The phase {code.Code} has active tasks (such as {task.Code}): deactivate them first."));
        }

        if (code.Type == EbillingCodeType.Task && !code.Active && active && code.PhaseId is { } phaseId
            && set.Codes.FirstOrDefault(c => c.Id == phaseId) is { Active: false } phase)
        {
            problems.Add(new("active", "phase-inactive", $"The task's phase {phase.Code} is inactive: reactivate it first."));
        }

        if (problems.Count > 0)
        {
            return Outcome<CodeSetDetail>.Invalid(problems);
        }

        code.Update(input.Name!, active);
        set.Touch(actor.Login, clock.Now);
        return await SaveAsync(set, ct);
    }

    /// <summary>The active codes of a set for the pickers, cached per Tenant for 60 s (Volumes and performance).</summary>
    public async Task<ActiveCodes?> ActiveCodesAsync(Guid setId, CancellationToken ct) =>
        await cache.GetOrCreateAsync(CacheKey(setId), async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CacheFor;
            var set = await db.EbillingCodeSets.AsNoTracking().Where(s => s.Id == setId).Select(s => new { s.Id, s.Key, s.Name }).FirstOrDefaultAsync(ct);
            if (set is null)
            {
                return null;
            }

            var codes = await db.EbillingCodes.AsNoTracking().Where(c => c.CodeSetId == setId)
                .OrderBy(c => c.Type).ThenBy(c => c.Code).ToListAsync(ct);
            var phases = codes.Where(c => c.Type == EbillingCodeType.Phase).ToDictionary(c => c.Id, c => c.Code);
            var active = codes.Where(c => c.Active).ToList();
            return new ActiveCodes(set.Id, set.Key, set.Name,
                active.Where(c => c.Type == EbillingCodeType.Phase).Select(c => new CodeOption(c.Code, c.Name, null)).ToList(),
                active.Where(c => c.Type == EbillingCodeType.Task && (c.PhaseId is not { } ph || active.Any(a => a.Id == ph))).Select(c => new CodeOption(c.Code, c.Name, c.PhaseId is { } p ? phases.GetValueOrDefault(p) : null)).ToList(),
                active.Where(c => c.Type == EbillingCodeType.Activity).Select(c => new CodeOption(c.Code, c.Name, null)).ToList());
        });

    private string CacheKey(Guid setId) => $"ebilling:codes:{tenant.SchemaName}:{setId}";

    private async Task<Outcome<CodeSetDetail>> SaveAsync(EbillingCodeSet set, CancellationToken ct)
    {
        // A code's change is the set's change: its version moves even when nothing on the set row itself did.
        if (db.Entry(set) is { State: EntityState.Unchanged } tracked)
        {
            tracked.State = EntityState.Modified;
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<CodeSetDetail>.Conflict();
        }

        cache.Remove(CacheKey(set.Id));
        return Outcome<CodeSetDetail>.Ok(CodeSetDetail.From(set));
    }

    private static List<FieldProblem> ValidateSet(string? name, string? description)
    {
        var problems = new List<FieldProblem>();
        if (string.IsNullOrWhiteSpace(name))
        {
            problems.Add(new("name", "required", "Enter the set's name."));
        }
        else if (name.Trim().Length > EbillingCodeSet.NameMaxLength)
        {
            problems.Add(new("name", "too-long", $"At most {EbillingCodeSet.NameMaxLength} characters."));
        }

        if (description?.Trim().Length > EbillingCodeSet.DescriptionMaxLength)
        {
            problems.Add(new("description", "too-long", $"At most {EbillingCodeSet.DescriptionMaxLength} characters."));
        }

        return problems;
    }

    private static void ValidateName(string? name, List<FieldProblem> problems)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            problems.Add(new("name", "required", "Enter the code's name."));
        }
        else if (name.Trim().Length > EbillingCode.NameMaxLength)
        {
            problems.Add(new("name", "too-long", $"At most {EbillingCode.NameMaxLength} characters."));
        }
    }
}

/// <summary>Billing reads the Tenant's Code Sets through this (ADR-0037 §2: a Profile's set must exist and be active).</summary>
internal sealed class EbillingCodeSetDirectory(TimeExpenseDbContext db) : IEbillingCodeSets
{
    public async Task<IReadOnlyDictionary<Guid, CodeSetRef>> GetAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, CodeSetRef>();
        }

        var list = ids.Distinct().ToList();
        return await db.EbillingCodeSets.AsNoTracking().Where(s => list.Contains(s.Id))
            .Select(s => new CodeSetRef(s.Id, s.Key, s.Name, s.Active)).ToDictionaryAsync(s => s.Id, cancellationToken);
    }
}

public sealed record CodeSetInput(string? Key, string? Name, string? Description, bool? Active);

public sealed record CodeInput(EbillingCodeType? Type, string? Code, string? Name, string? Phase, bool? Active);

public sealed record CodeSetKeyRef(Guid Id, string Key);

public sealed record CodeSetSummary(
    Guid Id, int Version, string Key, string Name, string? Description, bool Active, string? Source, string? SourceVersion, string? Notice, string? SeedKey, int Codes)
{
    public static CodeSetSummary From(EbillingCodeSet s, int codes) =>
        new(s.Id, s.Version, s.Key, s.Name, s.Description, s.Active, s.Source, s.SourceVersion, s.Notice, s.SeedKey, codes);
}

public sealed record CodeView(Guid Id, EbillingCodeType Type, string Code, string Name, string? Phase, bool Active);

public sealed record CodeSetDetail(
    Guid Id, int Version, string Key, string Name, string? Description, bool Active, string? Source, string? SourceVersion, string? Notice, string? SeedKey,
    IReadOnlyList<CodeView> Codes)
{
    public static CodeSetDetail From(EbillingCodeSet s)
    {
        var phases = s.Codes.Where(c => c.Type == EbillingCodeType.Phase).ToDictionary(c => c.Id, c => c.Code);
        return new(s.Id, s.Version, s.Key, s.Name, s.Description, s.Active, s.Source, s.SourceVersion, s.Notice, s.SeedKey,
            s.Codes.OrderBy(c => c.Type).ThenBy(c => c.Code, StringComparer.Ordinal)
                .Select(c => new CodeView(c.Id, c.Type, c.Code, c.Name, c.PhaseId is { } p ? phases.GetValueOrDefault(p) : null, c.Active)).ToList());
    }
}

public sealed record SeedSetView(
    string Key, string Name, string? Description, string Source, string Version, string Notice, int Phases, int Tasks, int Activities, int Expenses,
    IReadOnlyList<CodeSetKeyRef> Activated);

/// <summary>A code for a picker: its text, name and, for a task, its phase's code.</summary>
public sealed record CodeOption(string Code, string Name, string? Phase);

public sealed record ActiveCodes(Guid Id, string Key, string Name, IReadOnlyList<CodeOption> Phases, IReadOnlyList<CodeOption> Tasks, IReadOnlyList<CodeOption> Activities);
