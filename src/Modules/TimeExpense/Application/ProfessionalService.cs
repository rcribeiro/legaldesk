using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// Professionals (docs/specs/professionals.md, ADR-0033). The Person behind each one lives in Legal and is read through
/// <see cref="IPersonDirectory"/>; this module never reads Legal's tables.
/// </summary>
internal sealed partial class ProfessionalService(
    TimeExpenseDbContext db, IPersonDirectory persons, IRecordValidator records, TimeExpenseClock clock, IDataIssues dataIssues, MergedPersonRepair repair,
    IReferenceLists referenceLists, Platform.Identity.Contracts.IUserDirectory users)
{
    /// <summary>The fields the Professionals list may be sorted and filtered by (docs/ux/list-parity.md); filtered in memory, see ListAsync.</summary>
    public static readonly ListFields<ProfessionalListItem> Fields = new ListFields<ProfessionalListItem>()
        .Text("initials", r => r.Initials)
        .Text("name", r => r.Name)
        .Text("displayName", r => r.DisplayName)
        .Text("barNumber", r => r.BarNumber)
        .Text("login", r => r.Login)
        .Reference("categoryId", r => r.Category.Id)
        .Text("category", r => r.Category.Name)
        .Boolean("partner", r => r.Partner)
        .Boolean("reviewer", r => r.Reviewer)
        .Number("dailyHours", r => r.DailyHours)
        .Enum("status", r => r.Status)
        .Date("startedOn", r => r.StartedOn)
        .Date("leftOn", r => r.LeftOn)
        .Number("openIssues", r => r.OpenIssues)
        // This month's Office and Practice Group (docs/specs/pilot-fields.md §3), sorted by their names.
        .Reference("officeId", r => r.Office == null ? null : r.Office.Id, sortKey: r => r.Office == null ? null : r.Office.Name)
        .Reference("practiceGroupId", r => r.PracticeGroup == null ? null : r.PracticeGroup.Id, sortKey: r => r.PracticeGroup == null ? null : r.PracticeGroup.Name)
        .ThenBy(r => r.Initials)
        .SortByDefault("name");

    /// <summary>
    /// The list, with status counts and paging like Clients (docs/ux/reference-patterns.md). Filtered and sorted in memory:
    /// the name lives on the Person in another module (ADR-0007), and Tenants have at most a few thousand Professionals.
    /// Searching by CPF is for Tenant Admins only (<paramref name="canSeeTaxId"/>): for anyone else it would reveal whose CPF
    /// starts with what (LGPD).
    /// </summary>
    public async Task<ProfessionalPage> ListAsync(ProfessionalQuery q, ListCriteria<ProfessionalListItem> criteria, bool canSeeTaxId, CancellationToken ct)
    {
        var page = Math.Max(q.Page, 1);
        var pageSize = Math.Clamp(q.PageSize, 1, 100);
        if (await FilteredAsync(q, criteria, canSeeTaxId, ct) is not { } filtered)
        {
            return await ListAsync(q, criteria, canSeeTaxId, ct); // a Professional was still on a merged Person: read the repaired rows
        }

        var counts = new ProfessionalCounts(
            filtered.Count(r => r.Status == ProfessionalStatus.Active), filtered.Count(r => r.Status == ProfessionalStatus.Inactive), filtered.Count);
        if (q.Status is { } status)
        {
            filtered = filtered.Where(r => r.Status == status).ToList();
        }

        var items = criteria.Order(filtered, ListText.Comparer).Skip((page - 1) * pageSize).Take(pageSize).ToList();
        return new ProfessionalPage(items, filtered.Count, page, pageSize, counts);
    }

    /// <summary>Every Professional the list shows with these filters, in its order, as a CSV export (the CPF never: LGPD).</summary>
    public async Task<ListExport> ExportAsync(ProfessionalQuery q, ListCriteria<ProfessionalListItem> criteria, bool canSeeTaxId, CancellationToken ct)
    {
        var filtered = await FilteredAsync(q, criteria, canSeeTaxId, ct) ?? [];
        var rows = criteria.Order(q.Status is { } status ? filtered.Where(r => r.Status == status) : filtered, ListText.Comparer).ToList();
        return ListExport.Of(rows.Count, () => ListCsv.From(rows), [
            ("initials", r => r.Initials), ("name", r => r.Name), ("display_name", r => r.DisplayName), ("bar_number", r => r.BarNumber),
            ("login", r => r.Login), ("category_code", r => r.Category.Code), ("category", r => r.Category.Name), ("partner", r => r.Partner),
            ("reviewer", r => r.Reviewer), ("daily_hours", r => r.DailyHours), ("status", r => r.Status), ("started_on", r => r.StartedOn),
            ("left_on", r => r.LeftOn), ("office_code", r => r.Office?.Code), ("office", r => r.Office?.Name),
            ("practice_group_code", r => r.PracticeGroup?.Code), ("practice_group", r => r.PracticeGroup?.Name)]);
    }

    /// <summary>The list's filters, except the status (the status tabs count across it); null after repairing merged Persons.</summary>
    private async Task<List<ProfessionalListItem>?> FilteredAsync(
        ProfessionalQuery q, ListCriteria<ProfessionalListItem> criteria, bool canSeeTaxId, CancellationToken ct)
    {
        var query = db.Professionals.AsNoTracking();
        if (q.WithIssues is { } withIssues)
        {
            query = query.Where(p => (p.OpenDataIssues > 0) == withIssues);
        }

        if (q.WithLogin is { } withLogin)
        {
            query = query.Where(p => (p.Login != null) == withLogin);
        }

        var all = await query.ToListAsync(ct);
        var people = await persons.GetAsync(all.Select(p => p.PersonId).ToList(), ct);
        if (await repair.RepairAsync(people, ct))
        {
            return null;
        }

        var categories = await db.Categories.AsNoTracking().ToDictionaryAsync(c => c.Id, ct);
        var today = clock.Today;
        var (offices, groups) = await EntriesAsync(all.Select(p => p.PeriodFor(today)), ct);
        var rows = all.Select(p =>
        {
            var period = p.PeriodFor(today);
            var person = people.GetValueOrDefault(p.PersonId);
            var category = categories.GetValueOrDefault(period.CategoryId);
            return new ProfessionalListItem(
                p.Id, p.Initials, person?.Name ?? "", p.DisplayName, p.BarNumber, p.Login,
                new CategoryRef(period.CategoryId, category?.Code ?? "", category?.Name ?? ""),
                period.Partner, p.Reviewer, period.DailyHours, p.Status, p.StartedOn, p.LeftOn, p.OpenDataIssues,
                period.OfficeId is { } o ? offices.GetValueOrDefault(o) : null, period.PracticeGroupId is { } g ? groups.GetValueOrDefault(g) : null);
        });

        if (q.CategoryId is { } categoryId)
        {
            rows = rows.Where(r => r.Category.Id == categoryId);
        }

        if (q.Partner is { } partner)
        {
            rows = rows.Where(r => r.Partner == partner);
        }

        if (q.Ids is { Count: > 0 } ids)
        {
            rows = rows.Where(r => ids.Contains(r.Id)); // the labels of chosen filter values
        }

        if (q.Responsible == true)
        {
            // Who may be a Responsible Partner or Matter Reviewer (ADR-0051 §4): a partner this month, or flagged Reviewer.
            rows = rows.Where(r => r.Partner || r.Reviewer);
        }

        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var text = q.Search.Trim();
            var digits = new string(text.Where(char.IsAsciiDigit).ToArray());
            var taxIds = all.ToDictionary(p => p.Id, p => people.GetValueOrDefault(p.PersonId)?.TaxId);
            rows = rows.Where(r => Contains(r.Name, text) || Contains(r.Initials, text) || Contains(r.DisplayName, text)
                || Contains(r.BarNumber, text) || Contains(r.Login, text)
                || (canSeeTaxId && digits.Length >= 3 && taxIds[r.Id]?.StartsWith(digits, StringComparison.Ordinal) == true));
        }

        var result = criteria.Filter(rows).ToList();
        if (q.ReviewsPrebills == true)
        {
            // Who may review Pre-bills (docs/specs/prebill-review.md §3.2; owner decision 2026-12-04), for the Delegar and second-review
            // pickers. Last, over the rows every other filter left (a search narrows it to a few per keystroke): one read of the Tenant's
            // Profiles and of these Users only.
            var may = await users.MayEverAsync(result.Where(r => r.Login != null).Select(r => r.Login!).ToList(),
                [Platform.Identity.Contracts.Permissions.PrebillsReviewOwn, Platform.Identity.Contracts.Permissions.PrebillsReviewEdit], ct);
            result = result.Where(r => r.Login != null && may.Contains(r.Login.Trim().ToLowerInvariant())).ToList();
        }

        return result;
    }

    /// <summary>The Professional; the Person's CPF only when <paramref name="canSeeTaxId"/> (Tenant Admins, LGPD).</summary>
    public async Task<ProfessionalView?> GetAsync(Guid id, bool canSeeTaxId, CancellationToken ct) =>
        await db.Professionals.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct) is { } professional ? await ViewAsync(professional, ct, canSeeTaxId) : null;

    /// <summary>The signed-in User's Professional; a User without one can't record time (ADR-0033).</summary>
    public async Task<ProfessionalView?> ForLoginAsync(string login, CancellationToken ct)
    {
        var normalized = Professional.NormalizeLogin(login);
        return normalized is not null && await db.Professionals.AsNoTracking().FirstOrDefaultAsync(p => p.Login == normalized, ct) is { } professional
            ? await ViewAsync(professional, ct, canSeeTaxId: true) // one's own record
            : null;
    }

    /// <summary>Persons to choose from when adding a Professional, with the Professional each already is, if any.</summary>
    /// <remarks>CPFs matched and shown only with <paramref name="fullTaxIds"/> (<c>persons.view-tax-ids</c>, ADR-0036 §11).</remarks>
    public async Task<IReadOnlyList<PersonCandidate>> PersonCandidatesAsync(string search, bool fullTaxIds, CancellationToken ct)
    {
        var found = await persons.SearchAsync(search, 20, fullTaxIds, ct);
        var ids = found.Select(p => p.Id).ToList();
        var existing = await db.Professionals.AsNoTracking().Where(p => ids.Contains(p.PersonId))
            .Select(p => new { p.PersonId, p.Id, p.Initials }).ToListAsync(ct);
        return found.Select(p =>
        {
            var professional = existing.FirstOrDefault(e => e.PersonId == p.Id);
            return new PersonCandidate(p.Id, p.Kind, p.Name, p.TaxId, p.Email, professional?.Id, professional?.Initials);
        }).ToList();
    }

    public async Task<Outcome<ProfessionalView>> CreateAsync(CreateProfessional command, Actor actor, CancellationToken ct)
    {
        var problems = new List<FieldProblem>();
        var person = (await persons.GetAsync([command.PersonId], ct)).GetValueOrDefault(command.PersonId);
        if (person is null || person.MergedIntoId is not null)
        {
            problems.Add(new("personId", "not-found", "This Person does not exist."));
        }
        else if (person.Kind != PersonKinds.Individual)
        {
            problems.Add(new("personId", "person-not-individual", "A Professional is an individual: choose a Person of that kind."));
        }
        else if (await db.Professionals.AsNoTracking().Where(p => p.PersonId == person.Id).Select(p => p.Initials).FirstOrDefaultAsync(ct) is { } initials)
        {
            problems.Add(new("personId", "already-professional", $"This Person is already the Professional {initials}."));
        }

        var period = command.Period;
        problems.AddRange(await ValidateAsync(null, command.Data, period, Professional.Month(command.Data.StartedOn), current: null, ct));
        if (problems.Count == 0)
        {
            problems.AddRange(await ValidateRecordAsync(person!, command.Data, period, ProfessionalStatus.Active, leftOn: null, actor, ct));
        }

        if (problems.Count > 0)
        {
            return Outcome<ProfessionalView>.Invalid(problems);
        }

        var professional = Professional.Create(person!.Id, command.Data, period.Values, actor.Login, clock.Now);
        db.Professionals.Add(professional);
        await db.SaveChangesAsync(ct);
        return Outcome<ProfessionalView>.Ok(await ViewAsync(professional, ct, canSeeTaxId: actor.Can(Platform.Identity.Contracts.Permissions.PersonsViewTaxIds)));
    }

    public async Task<Outcome<ProfessionalView>> UpdateAsync(Guid id, UpdateProfessional command, Actor actor, CancellationToken ct)
    {
        var professional = await db.Professionals.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (professional is null)
        {
            return Outcome<ProfessionalView>.Missing();
        }

        if (professional.Version != command.Version)
        {
            return Outcome<ProfessionalView>.Conflict();
        }

        // No period sent: the periods stay as they are (ADR-0033). Sent: they apply from effectiveFrom onward if they differ from
        // that month's values.
        var current = professional.PeriodFor(clock.Today);
        var period = command.Period ?? new PeriodInput(current.CategoryId, current.Partner, current.DailyHours, OfficeId: current.OfficeId, PracticeGroupId: current.PracticeGroupId);
        var effectiveFrom = Professional.Month(period.EffectiveFrom ?? clock.Today);
        var problems = await ValidateAsync(professional, command.Data, period, command.Period is null ? null : effectiveFrom, professional.PeriodFor(effectiveFrom), ct);
        if (professional.LeftOn is { } leftOn && command.Data.StartedOn > leftOn)
        {
            problems.Add(new("startedOn", "after-end-date", "The start date can't be after the end date."));
        }

        var person = (await persons.GetAsync([professional.PersonId], ct)).GetValueOrDefault(professional.PersonId);
        if (problems.Count == 0)
        {
            problems.AddRange(await ValidateRecordAsync(person, command.Data, period, professional.Status, professional.LeftOn, actor, ct));
        }

        if (problems.Count > 0)
        {
            return Outcome<ProfessionalView>.Invalid(problems);
        }

        if (command.Period is null)
        {
            professional.UpdateFields(command.Data, actor.Login, clock.Now);
        }
        else
        {
            professional.Update(command.Data, period.Values, effectiveFrom, actor.Login, clock.Now);
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<ProfessionalView>.Conflict();
        }

        await TimeExpenseDataIssues.ResolveAfterSaveAsync(dataIssues, db, professional, person, actor.Login, ct);
        return Outcome<ProfessionalView>.Ok(await ViewAsync(professional, ct, canSeeTaxId: actor.Can(Platform.Identity.Contracts.Permissions.PersonsViewTaxIds)));
    }

    public async Task<Outcome<ProfessionalView>> DeactivateAsync(Guid id, string? reason, DateOnly? leftOn, int? version, Actor actor, CancellationToken ct)
    {
        var professional = await db.Professionals.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (professional is null)
        {
            return Outcome<ProfessionalView>.Missing();
        }

        if (version is { } v && v != professional.Version)
        {
            return Outcome<ProfessionalView>.Conflict();
        }

        var on = leftOn ?? clock.Today;
        if (on > clock.Today)
        {
            return Outcome<ProfessionalView>.Invalid("leftOn", "future-date", "The end date can't be in the future.");
        }

        if (on < professional.StartedOn)
        {
            return Outcome<ProfessionalView>.Invalid("leftOn", "before-start-date", "The end date can't be before the start date.");
        }

        return await ChangeAsync(professional, () => professional.Deactivate(on, reason ?? "", actor.Login, clock.Now), actor, ct);
    }

    public async Task<Outcome<ProfessionalView>> ReactivateAsync(Guid id, string? reason, int? version, Actor actor, CancellationToken ct)
    {
        var professional = await db.Professionals.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (professional is null)
        {
            return Outcome<ProfessionalView>.Missing();
        }

        return version is { } v && v != professional.Version
            ? Outcome<ProfessionalView>.Conflict()
            : await ChangeAsync(professional, () => professional.Reactivate(reason ?? "", actor.Login, clock.Now), actor, ct);
    }

    /// <summary>
    /// Corrects the Office and Practice Group of one Professional Period only (a migrated month without them, a wrong past
    /// Office), leaving its Category, partner flag and hours and every later period as they are; recorded with the reason in the
    /// Professional's history. Any existing entry may be chosen, active or not: a past month may name an Office closed since.
    /// </summary>
    public async Task<Outcome<ProfessionalView>> CorrectPeriodAsync(Guid id, Guid periodId, CorrectPeriodInput input, Actor actor, CancellationToken ct)
    {
        var professional = await db.Professionals.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (professional is null || professional.Periods.All(p => p.Id != periodId))
        {
            return Outcome<ProfessionalView>.Missing();
        }

        if (professional.Version != input.Version)
        {
            return Outcome<ProfessionalView>.Conflict();
        }

        var problems = new List<FieldProblem>();
        if (string.IsNullOrWhiteSpace(input.Reason))
        {
            problems.Add(new("reason", "reason-required", "A reason is required."));
        }

        foreach (var (path, list, value) in new[] { ("officeId", ReferenceList.Office, input.OfficeId), ("practiceGroupId", ReferenceList.PracticeGroup, input.PracticeGroupId) })
        {
            if (value is not { } entryId)
            {
                problems.Add(new(path, "required", list == ReferenceList.Office ? "Choose the Office." : "Choose the Practice Group."));
            }
            else if (!(await referenceLists.GetAsync(list, [entryId], ct)).ContainsKey(entryId))
            {
                problems.Add(new(path, "not-found", "This entry does not exist."));
            }
        }

        if (problems.Count > 0)
        {
            return Outcome<ProfessionalView>.Invalid(problems);
        }

        db.StatusChanges.Add(professional.CorrectPeriod(periodId, input.OfficeId!.Value, input.PracticeGroupId!.Value, input.Reason!, actor.Login, clock.Now));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<ProfessionalView>.Conflict();
        }

        await TimeExpenseDataIssues.ResolveMissingEntriesAsync(dataIssues, professional, actor.Login, ct);
        return Outcome<ProfessionalView>.Ok(await ViewAsync(professional, ct, canSeeTaxId: actor.Can(Platform.Identity.Contracts.Permissions.PersonsViewTaxIds)));
    }

    public async Task<IReadOnlyList<StatusChange>> HistoryAsync(Guid id, CancellationToken ct) =>
        await db.StatusChanges.AsNoTracking().Where(s => s.ProfessionalId == id).OrderByDescending(s => s.ChangedAt).ToListAsync(ct);

    private async Task<Outcome<ProfessionalView>> ChangeAsync(Professional professional, Func<StatusChange> change, Actor actor, CancellationToken ct)
    {
        try
        {
            db.StatusChanges.Add(change());
        }
        catch (DomainException e)
        {
            return Outcome<ProfessionalView>.Invalid(e.Code == "reason-required" ? "reason" : "status", e.Code, e.Message);
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<ProfessionalView>.Conflict();
        }

        await TimeExpenseDataIssues.ResolveAfterStatusChangeAsync(dataIssues, professional.Id, actor.Login, ct);
        // A deactivated duplicate leaves one active Professional for the Person (ADR-0033).
        await TimeExpenseDataIssues.ResolveSharedPersonAsync(dataIssues, db, professional.PersonId, actor.Login, ct);
        return Outcome<ProfessionalView>.Ok(await ViewAsync(professional, ct, canSeeTaxId: actor.Can(Platform.Identity.Contracts.Permissions.PersonsViewTaxIds)));
    }

    private async Task<List<FieldProblem>> ValidateAsync(
        Professional? existing, ProfessionalData data, PeriodInput period, DateOnly? effectiveFrom, ProfessionalPeriod? current, CancellationToken ct)
    {
        var problems = new List<FieldProblem>();
        var initials = data.Initials?.Trim() ?? "";
        if (initials.Length == 0)
        {
            problems.Add(new("initials", "required", "The initials are required."));
        }
        else if (initials.Length > Professional.InitialsMaxLength)
        {
            problems.Add(new("initials", "too-long", $"At most {Professional.InitialsMaxLength} characters."));
        }
        else
        {
            var upper = initials.ToUpperInvariant(); // stored upper case, as LegalDesk 12 does
            if (await db.Professionals.AsNoTracking().AnyAsync(p => p.Id != (existing == null ? Guid.Empty : existing.Id) && p.Initials == upper, ct))
            {
                problems.Add(new("initials", "duplicate-initials", "Another Professional already has these initials."));
            }
        }

        if (data.DisplayName?.Trim().Length > Professional.DisplayNameMaxLength)
        {
            problems.Add(new("displayName", "too-long", $"At most {Professional.DisplayNameMaxLength} characters."));
        }

        if (data.BarNumber?.Trim().Length > Professional.BarNumberMaxLength)
        {
            problems.Add(new("barNumber", "too-long", $"At most {Professional.BarNumberMaxLength} characters."));
        }

        if (data.Notes?.Trim().Length > 10_000)
        {
            problems.Add(new("notes", "too-long", "At most 10,000 characters."));
        }

        if (Professional.NormalizeLogin(data.Login) is { } login)
        {
            if (login.Length > Professional.LoginMaxLength || !LoginPattern().IsMatch(login))
            {
                problems.Add(new("login", "invalid-login", "Use the sign-in user name: letters, digits and . _ @ - only."));
            }
            else if (await db.Professionals.AsNoTracking().Where(p => p.Login == login && p.Id != (existing == null ? Guid.Empty : existing.Id))
                .Select(p => p.Initials).FirstOrDefaultAsync(ct) is { } holder)
            {
                problems.Add(new("login", "duplicate-login", $"This user name already belongs to the Professional {holder}."));
            }
        }

        if (period.DailyHours is < 0 or > 24 || decimal.Round(period.DailyHours, 2) != period.DailyHours)
        {
            problems.Add(new("period.dailyHours", "invalid-daily-hours", "Enter between 0 and 24 hours, with up to two decimals."));
        }

        if (effectiveFrom is { } from && from < Professional.Month(data.StartedOn))
        {
            problems.Add(new("period.effectiveFrom", "before-start-date", "The change can't take effect before the start date's month."));
        }

        var category = await db.Categories.AsNoTracking().FirstOrDefaultAsync(c => c.Id == period.CategoryId, ct);
        if (category is null)
        {
            problems.Add(new("period.categoryId", "required", "Choose a Category."));
        }
        else if (!category.Active && current?.CategoryId != category.Id)
        {
            problems.Add(new("period.categoryId", "category-inactive", "This Category is inactive and can't be chosen."));
        }

        // Office and Practice Group: required on every Professional Period (owner, 2026-12-01; ADR-0054 §4: the Office gives the
        // Professional's calendar), active entries when new or changed (docs/specs/pilot-fields.md §3). A migrated period still
        // missing one keeps its Data Issue until someone saves the Professional with both.
        foreach (var (path, list, value, saved) in new[]
        {
            ("period.officeId", ReferenceList.Office, period.OfficeId, current?.OfficeId),
            ("period.practiceGroupId", ReferenceList.PracticeGroup, period.PracticeGroupId, current?.PracticeGroupId),
        })
        {
            if (value is null)
            {
                problems.Add(new(path, "required", list == ReferenceList.Office ? "Choose the Office." : "Choose the Practice Group."));
                continue;
            }

            if (value == saved)
            {
                continue;
            }

            var id = value.Value;
            var entry = (await referenceLists.GetAsync(list, [id], ct)).GetValueOrDefault(id);
            if (entry is null)
            {
                problems.Add(new(path, "not-found", "This entry does not exist."));
            }
            else if (!entry.Active)
            {
                problems.Add(new(path, "entry-inactive", "This entry is inactive; choose an active one."));
            }
        }

        return problems;
    }

    /// <summary>Custom Fields and Layout-required fields, through the Configuration module (ADR-0019).</summary>
    private async Task<IEnumerable<FieldProblem>> ValidateRecordAsync(
        PersonSummary? person, ProfessionalData data, PeriodInput period, ProfessionalStatus status, DateOnly? leftOn, Actor actor, CancellationToken ct)
    {
        var category = await db.Categories.AsNoTracking().Where(c => c.Id == period.CategoryId).Select(c => c.Code).FirstOrDefaultAsync(ct);
        var record = new Dictionary<string, object?>
        {
            ["initials"] = data.Initials,
            ["name"] = person?.Name,
            ["displayName"] = data.DisplayName,
            ["barNumber"] = data.BarNumber,
            ["category"] = category,
            ["officeId"] = period.OfficeId?.ToString(),
            ["practiceGroupId"] = period.PracticeGroupId?.ToString(),
            ["partner"] = period.Partner,
            ["reviewer"] = data.Reviewer,
            ["dailyHours"] = (double)period.DailyHours,
            ["startedOn"] = data.StartedOn,
            ["leftOn"] = leftOn,
            ["status"] = status.ToString(),
            ["login"] = Professional.NormalizeLogin(data.Login),
            ["notes"] = data.Notes,
            ["custom"] = JsonPlain.ToDictionary(data.CustomFields),
        };
        var problems = await records.ValidateAsync(ProfessionalEntity.EntityName, record, actor.ToLayoutUser(), clock.Today, ct);
        return problems.Select(p => new FieldProblem(p.Path, p.Code, p.Message));
    }

    private async Task<ProfessionalView> ViewAsync(Professional professional, CancellationToken ct, bool canSeeTaxId)
    {
        var personId = professional.PersonId;
        var person = (await persons.GetAsync([personId], ct)).GetValueOrDefault(personId);
        if (person?.MergedIntoId is not null)
        {
            // Still on a merged Person (the merge handler failed): repair it now and show the surviving Person.
            await repair.RepairAsync(new Dictionary<Guid, PersonSummary> { [person.Id] = person }, ct);
            personId = await repair.SurvivorAsync(person, ct);
            person = (await persons.GetAsync([personId], ct)).GetValueOrDefault(personId);
        }

        var ids = professional.Periods.Select(p => p.CategoryId).Distinct().ToList();
        var categories = await db.Categories.AsNoTracking().Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        CategoryRef Ref(Guid id) => categories.TryGetValue(id, out var c) ? new(c.Id, c.Code, c.Name) : new(id, "", "");
        var today = clock.Today;
        var current = professional.PeriodFor(today);
        var (offices, groups) = await EntriesAsync(professional.Periods, ct);
        PeriodView View(ProfessionalPeriod p) => new(p.StartsOn, Ref(p.CategoryId), p.Partner, p.DailyHours,
            p.OfficeId is { } o ? offices.GetValueOrDefault(o) : null, p.PracticeGroupId is { } g ? groups.GetValueOrDefault(g) : null, p.Id);
        return new ProfessionalView(
            professional.Id, professional.Version, personId,
            person is null ? null : new PersonRef(person.Id, person.Kind, person.Name, canSeeTaxId ? person.TaxId : null, person.Email),
            professional.Initials, professional.DisplayName, professional.BarNumber, professional.Reviewer, professional.StartedOn, professional.LeftOn,
            professional.Status, professional.Login, professional.Notes, professional.CustomFields,
            View(current),
            professional.Periods.Select(View).ToList(),
            professional.CreatedBy, professional.CreatedAt, professional.UpdatedBy, professional.UpdatedAt);
    }

    /// <summary>The Offices and Practice Groups of these periods, read from Legal in one call each.</summary>
    private async Task<(IReadOnlyDictionary<Guid, ReferenceEntrySummary> Offices, IReadOnlyDictionary<Guid, ReferenceEntrySummary> Groups)> EntriesAsync(
        IEnumerable<ProfessionalPeriod> periods, CancellationToken ct)
    {
        var list = periods.ToList();
        var offices = await referenceLists.GetAsync(ReferenceList.Office, list.Select(p => p.OfficeId).OfType<Guid>().Distinct().ToList(), ct);
        var groups = await referenceLists.GetAsync(ReferenceList.PracticeGroup, list.Select(p => p.PracticeGroupId).OfType<Guid>().Distinct().ToList(), ct);
        return (offices, groups);
    }

    private static bool Contains(string? value, string text) =>
        value is not null && CultureInfo.InvariantCulture.CompareInfo.IndexOf(value, text, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

    [GeneratedRegex("^[a-z0-9][a-z0-9._@-]*$")]
    private static partial Regex LoginPattern();
}

/// <summary>The values of the Professional Period being edited, and from which month they apply (ADR-0033).</summary>
public sealed record PeriodInput(
    Guid CategoryId, bool Partner, decimal DailyHours, DateOnly? EffectiveFrom = null, Guid? OfficeId = null, Guid? PracticeGroupId = null)
{
    public PeriodValues Values => new(CategoryId, Partner, DailyHours, OfficeId, PracticeGroupId);
}

public sealed record CreateProfessional(Guid PersonId, ProfessionalData Data, PeriodInput Period);

/// <summary>An edit; <paramref name="Period"/> null leaves the Professional Periods untouched.</summary>
public sealed record UpdateProfessional(int Version, ProfessionalData Data, PeriodInput? Period);

public sealed record ProfessionalQuery(
    string? Search, ProfessionalStatus? Status, Guid? CategoryId, bool? Partner, bool? WithLogin, bool? WithIssues, int Page, int PageSize,
    bool? Responsible = null, IReadOnlyList<Guid>? Ids = null, bool? ReviewsPrebills = null);

public sealed record CategoryRef(Guid Id, string Code, string Name);

public sealed record PersonRef(Guid Id, string Kind, string Name, string? TaxId, string? Email);

public sealed record ProfessionalListItem(
    Guid Id, string Initials, string Name, string? DisplayName, string? BarNumber, string? Login, CategoryRef Category, bool Partner, bool Reviewer,
    decimal DailyHours, ProfessionalStatus Status, DateOnly StartedOn, DateOnly? LeftOn, int OpenIssues,
    ReferenceEntrySummary? Office = null, ReferenceEntrySummary? PracticeGroup = null);

/// <summary>How many rows each status tab holds, given the other filters.</summary>
public sealed record ProfessionalCounts(int Active, int Inactive, int All);

public sealed record ProfessionalPage(IReadOnlyList<ProfessionalListItem> Items, int Total, int Page, int PageSize, ProfessionalCounts Counts);

public sealed record PeriodView(
    DateOnly StartsOn, CategoryRef Category, bool Partner, decimal DailyHours, ReferenceEntrySummary? Office = null, ReferenceEntrySummary? PracticeGroup = null,
    Guid? Id = null);

/// <summary>A correction of one period's Office and Practice Group, with the version read and why.</summary>
public sealed record CorrectPeriodInput(int Version, Guid? OfficeId, Guid? PracticeGroupId, string? Reason);

/// <summary>A Professional as the API returns it: <see cref="Current"/> is this month's period, <see cref="Periods"/> the history.</summary>
public sealed record ProfessionalView(
    Guid Id, int Version, Guid PersonId, PersonRef? Person, string Initials, string? DisplayName, string? BarNumber, bool Reviewer,
    DateOnly StartedOn, DateOnly? LeftOn, ProfessionalStatus Status, string? Login, string? Notes, JsonObject Custom,
    PeriodView Current, IReadOnlyList<PeriodView> Periods, string CreatedBy, DateTimeOffset CreatedAt, string UpdatedBy, DateTimeOffset UpdatedAt);

public sealed record PersonCandidate(Guid Id, string Kind, string Name, string? TaxId, string? Email, Guid? ProfessionalId, string? ProfessionalInitials);
