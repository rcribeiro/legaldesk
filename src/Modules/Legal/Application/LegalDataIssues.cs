using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Platform.DataIssues.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Legal.Application;

/// <summary>
/// The Legal module's Data Issue codes (ADR-0028; docs/specs/migration-clients-matters.md) and which save resolves them.
/// </summary>
internal static class LegalDataIssues
{
    public const string Person = "person";
    public const string Client = "client";
    public const string Matter = "matter";
    public const string Office = "office";

    /// <summary>A migrated Office whose legacy city matched no IBGE Municipality: it has only whole-firm and national holidays (ADR-0054).</summary>
    public const string OfficeMunicipalityNotFound = "office-municipality-not-found";

    /// <summary>A migrated Office whose legacy country is no ISO 3166-1 country: kept in Brazil.</summary>
    public const string OfficeCountryUnknown = "office-country-unknown";

    /// <summary>The Matter Code its format writes is another Matter's: it keeps another code until a Tenant Admin decides (ADR-0049).</summary>
    public const string CodeCollision = "matter-code-collision";
    public const string InvalidTaxId = "invalid-tax-id";
    public const string MissingTaxId = "missing-tax-id";
    public const string MissingName = "missing-name";
    public const string InvalidEmail = "invalid-email";
    public const string UnknownCountry = "unknown-country";
    public const string UnknownMunicipality = "unknown-municipality";
    public const string AddressWithoutStreet = "address-without-street";
    public const string MainAddressNotFound = "main-address-not-found";
    public const string PossibleDuplicate = "possible-duplicate";
    public const string CloseDateInferred = "close-date-inferred";
    public const string OpenDateInferred = "open-date-inferred";
    public const string DuplicateTitle = "duplicate-title";
    public const string InvalidParent = "invalid-parent";
    public const string PayorFallbackToClient = MatterPayorIssues.FallbackToClient;
    public const string PayorContactAddressOfOtherPerson = MatterPayorIssues.ContactAddressOfOtherPerson;
    public const string PayorAddressNotFound = MatterPayorIssues.AddressNotFound;

    // A legacy reference the Pre-load can't find: the field is left empty (docs/specs/pilot-fields.md §5).
    public const string ClientGroupNotFound = "client-group-not-found";
    public const string OfficeNotFound = "office-not-found";
    public const string PracticeAreaNotFound = "practice-area-not-found";
    public const string PracticeSubareaNotFound = "practice-subarea-not-found";
    public const string ResponsiblePartnerNotFound = "responsible-partner-not-found";
    public const string RequestingProfessionalNotFound = "requesting-professional-not-found";
    public const string OriginatingProfessionalNotFound = "originating-professional-not-found";
    public const string ReviewerNotFound = "reviewer-not-found";

    // Other Reviewers (docs/specs/time-review-by-matter.md §6): one not migrated is left out; past the first 20, the rest.
    public const string ReviewerNotMigrated = "reviewer-not-migrated";
    public const string TooManyReviewers = "too-many-reviewers";

    /// <summary>The name given to a Person the legacy system had without one (with a <see cref="MissingName"/> issue).</summary>
    public const string NoNamePlaceholder = "(sem nome)";

    /// <summary>
    /// Saving a Person's identity validly settles every issue about its fields (the User has seen and confirmed them); a
    /// possible duplicate is settled only when no other Person shares the tax ID (or by merging), and an unknown Municipality
    /// only when every Brazilian address has one.
    /// </summary>
    public static async Task ResolveAfterPersonSaveAsync(IDataIssues issues, LegalDbContext db, Person person, string? previousTaxId, string user, CancellationToken ct)
    {
        // A Brazilian address still without a Municipality keeps its issue open: the User saved other fields, not that one.
        var stillWithoutMunicipality = person.ActiveAddresses.Any(a => a.Country == "BR" && a.MunicipalityCode is null);
        var open = (await issues.ForRecordAsync(Person, person.Id, ct)).Where(i => i.Status == DataIssueStatus.Open).Select(i => i.Code);
        await issues.ResolveAsync(Person, person.Id,
            open.Where(c => c != PossibleDuplicate && !(c == UnknownMunicipality && stillWithoutMunicipality)).ToList(), user, ct);

        // A tax ID now held by a single Person is no longer a possible duplicate, whether it was this one's old or new tax ID.
        foreach (var taxId in new[] { previousTaxId, person.TaxId }.OfType<string>().Distinct(StringComparer.Ordinal))
        {
            var holders = await db.Persons.AsNoTracking().Where(p => p.TaxId == taxId && p.MergedIntoId == null).Select(p => p.Id).Take(2).ToListAsync(ct);
            if (holders.Count == 1)
            {
                await issues.ResolveAsync(Person, holders[0], [PossibleDuplicate], user, ct);
            }
        }

        if (person.TaxId is null)
        {
            await issues.ResolveAsync(Person, person.Id, [PossibleDuplicate], user, ct);
        }
    }

    /// <summary>
    /// Saving a Matter validly settles its title and parent issues (the User has seen and confirmed them). Its Payor issues are
    /// settled by saving its Billing Arrangement's Payors (ADR-0045 §4).
    /// </summary>
    /// <remarks>An inferred close date is settled by closing or reopening, not by saving (see <see cref="ResolveAfterStatusChangeAsync"/>).</remarks>
    public static async Task ResolveAfterMatterSaveAsync(IDataIssues issues, Guid matterId, string user, CancellationToken ct)
    {
        var open = (await issues.ForRecordAsync(Matter, matterId, ct)).Where(i => i.Status == DataIssueStatus.Open).Select(i => i.Code);
        await issues.ResolveAsync(Matter, matterId, open.Where(c => c != CloseDateInferred && !MatterPayorIssues.Codes.Contains(c)).ToList(), user, ct);
    }

    /// <summary>Saving an Office's location settles its country issue, and its Municipality issue once it has one (or is abroad).</summary>
    public static async Task ResolveAfterOfficeSaveAsync(IDataIssues issues, Domain.Office office, string user, CancellationToken ct)
    {
        var codes = new List<string> { OfficeCountryUnknown };
        if (office.MunicipalityCode is not null || office.CountryCode != Domain.Office.DefaultCountry)
        {
            codes.Add(OfficeMunicipalityNotFound);
        }

        await issues.ResolveAsync(Office, office.Id, codes, user, ct);
    }

    /// <summary>Closing or reopening sets the status explicitly, so an inferred close date no longer stands.</summary>
    public static Task ResolveAfterStatusChangeAsync(IDataIssues issues, string entity, Guid recordId, string user, CancellationToken ct) =>
        issues.ResolveAsync(entity, recordId, [CloseDateInferred], user, ct);
}

/// <summary>Labels and screen links of Legal records in the Data Issues list (glossary: Data Issue).</summary>
internal sealed class LegalDataIssueRecords(LegalDbContext db) : IDataIssueRecords
{
    public IReadOnlyCollection<string> Entities { get; } = [LegalDataIssues.Person, LegalDataIssues.Client, LegalDataIssues.Matter, LegalDataIssues.Office];

    /// <summary>A Person's invalid or shared CPF is personal data: shown in full only with persons.view-tax-ids (ADR-0036 §11, LGPD).</summary>
    public string? LegacyValuePermission(string entity, string code) =>
        entity == LegalDataIssues.Person && code is LegalDataIssues.InvalidTaxId or LegalDataIssues.PossibleDuplicate
            ? Platform.Identity.Contracts.Permissions.PersonsViewTaxIds
            : null;

    public IReadOnlyCollection<string> LegacyValuePermissions { get; } = [Platform.Identity.Contracts.Permissions.PersonsViewTaxIds];

    /// <summary>
    /// The tax id masked: a CPF as <c>***.456.789-**</c>, a CNPJ (14 digits, public company data) as it is, anything else with every
    /// digit hidden. A possible duplicate's value is "{tax id} (legacy: ids)": only the tax id is masked.
    /// </summary>
    public string? MaskLegacyValue(string entity, string code, string? value)
    {
        if (value is null)
        {
            return null;
        }

        var cut = code == LegalDataIssues.PossibleDuplicate && value.IndexOf(" (", StringComparison.Ordinal) is var at and > 0 ? at : value.Length;
        var digits = new string([.. value[..cut].Where(char.IsAsciiDigit)]);
        var masked = digits.Length switch
        {
            14 => value[..cut],
            11 => TaxId.MaskCpf(digits)!,
            _ => new string([.. value[..cut].Select(c => char.IsAsciiDigit(c) ? '*' : c)]),
        };
        return masked + value[cut..];
    }

    public async Task<IReadOnlyDictionary<Guid, DataIssueRecord>> DescribeAsync(string entity, IReadOnlyCollection<Guid> recordIds, CancellationToken ct)
    {
        var result = new Dictionary<Guid, DataIssueRecord>();
        foreach (var chunk in recordIds.Chunk(500)) // Oracle allows at most 1,000 values in an IN list
        {
            switch (entity)
            {
                case LegalDataIssues.Person:
                    foreach (var p in await db.Persons.AsNoTracking().Where(p => chunk.Contains(p.Id))
                        .Select(p => new { p.Id, p.Name, p.TaxId, ClientId = db.Clients.Where(c => c.PersonId == p.Id).OrderBy(c => c.Code).Select(c => (Guid?)c.Id).FirstOrDefault() })
                        .ToListAsync(ct))
                    {
                        // The label only tells records apart: its CPF is always masked (LGPD); the record's screen applies persons.view-tax-ids.
                        result[p.Id] = new($"{p.Name}{(p.TaxId is null ? "" : $" ({TaxId.MaskCpf(p.TaxId)})")}", p.ClientId is { } c ? $"/clients/{c}" : null);
                    }
                    break;
                case LegalDataIssues.Client:
                    foreach (var c in await db.Clients.AsNoTracking().Where(c => chunk.Contains(c.Id)).Select(c => new { c.Id, c.Code, c.Person.Name }).ToListAsync(ct))
                    {
                        result[c.Id] = new($"{c.Code} · {c.Name}", $"/clients/{c.Id}");
                    }
                    break;
                case LegalDataIssues.Matter:
                    foreach (var m in await db.Matters.AsNoTracking().Where(m => chunk.Contains(m.Id)).Select(m => new { m.Id, m.Number, m.Title, m.Client.Code }).ToListAsync(ct))
                    {
                        result[m.Id] = new($"{m.Code}/{m.Number} · {m.Title}", $"/matters/{m.Id}");
                    }
                    break;
                case LegalDataIssues.Office:
                    foreach (var o in await db.Offices.AsNoTracking().Where(o => chunk.Contains(o.Id)).Select(o => new { o.Id, o.Code, o.Name }).ToListAsync(ct))
                    {
                        result[o.Id] = new(o.Code is null ? o.Name : $"{o.Code} · {o.Name}", "/reference-lists?list=offices");
                    }
                    break;
            }
        }

        return result;
    }

    public async Task OpenIssuesChangedAsync(string entity, IReadOnlyDictionary<Guid, int> openIssues, CancellationToken ct)
    {
        // Grouped by count, in chunks: a Pre-load touches thousands of records at once.
        foreach (var group in openIssues.GroupBy(r => r.Value))
        {
            foreach (var chunk in group.Select(r => r.Key).Chunk(500))
            {
                var count = group.Key;
                _ = entity switch
                {
                    LegalDataIssues.Person => await db.Persons.Where(p => chunk.Contains(p.Id)).ExecuteUpdateAsync(s => s.SetProperty(p => p.OpenDataIssues, count), ct),
                    LegalDataIssues.Client => await db.Clients.Where(c => chunk.Contains(c.Id)).ExecuteUpdateAsync(s => s.SetProperty(c => c.OpenDataIssues, count), ct),
                    LegalDataIssues.Matter => await db.Matters.Where(m => chunk.Contains(m.Id)).ExecuteUpdateAsync(s => s.SetProperty(m => m.OpenDataIssues, count), ct),
                    _ => 0,
                };
            }
        }
    }
}
