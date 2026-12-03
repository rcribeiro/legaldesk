using LegalDesk.Modules.Legal.Application;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Modules.Legal.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Modules.Legal.Demo;

/// <summary>
/// The demo Tenant's Persons, Offices, Clients and Matters (<c>make seed</c>; SYNTHETIC data only, ADR-0015). Each method finds
/// what an earlier run made and makes it only when missing, through the same services the screens use, so a re-run adds
/// nothing and every rule still applies. Only the host's seed verb calls it.
/// </summary>
public sealed class LegalDemoData(IServiceProvider services)
{
    private static readonly Actor Seed = new("seed", ["tenant-admin", "user"]);

    private LegalDbContext Db => services.GetRequiredService<LegalDbContext>();

    /// <summary>The Practice Group named <paramref name="name"/>, made if missing (every Professional Period has one).</summary>
    public async Task<Guid> EnsurePracticeGroupAsync(string code, string name, CancellationToken ct)
    {
        if (await Db.PracticeGroups.AsNoTracking().Where(g => g.Code == code || g.Name == name).Select(g => (Guid?)g.Id).FirstOrDefaultAsync(ct) is { } id)
        {
            return id;
        }

        var created = await services.GetRequiredService<ReferenceListService>()
            .CreateAsync<PracticeGroup>(new ReferenceEntryData(code, name, null, null, Active: true), null, null, Seed, ct);
        return Check(created, $"practice group {code}").Id;
    }

    /// <summary>The Office named <paramref name="name"/>, made if missing.</summary>
    public async Task<Guid> EnsureOfficeAsync(string code, string name, CancellationToken ct)
    {
        if (await Db.Offices.AsNoTracking().Where(o => o.Code == code || o.Name == name).Select(o => (Guid?)o.Id).FirstOrDefaultAsync(ct) is { } id)
        {
            return id;
        }

        var created = await services.GetRequiredService<ReferenceListService>()
            .CreateAsync<Office>(new ReferenceEntryData(code, name, null, null, Active: true), null, null, Seed, ct);
        return Check(created, $"office {code}").Id;
    }

    /// <summary>
    /// The individual with the CPF made from <paramref name="cpfBase"/> (9 digits), made if missing. A Person that already has the
    /// CPF is reused as it is.
    /// </summary>
    public async Task<Guid> EnsureIndividualAsync(string name, string cpfBase, string? email, CancellationToken ct)
    {
        var cpf = Cpf(cpfBase);
        if (await FindByTaxIdAsync(cpf, ct) is { } id)
        {
            return id;
        }

        var created = await services.GetRequiredService<PersonService>()
            .CreateAsync(new PersonData(PersonKind.Individual, name, TaxId: cpf, Email: email), Seed, ct);
        return Check(created, $"person {name}").Id;
    }

    /// <summary>A company with the CNPJ made from <paramref name="cnpjBase"/> (12 digits), with a main address in São Paulo, made if missing.</summary>
    public async Task<Guid> EnsureCompanyAsync(string name, string cnpjBase, CancellationToken ct)
    {
        var cnpj = Cnpj(cnpjBase);
        if (await FindByTaxIdAsync(cnpj, ct) is { } id)
        {
            return id;
        }

        var created = await services.GetRequiredService<PersonService>().CreateAsync(Company(name, cnpj), Seed, ct);
        return Check(created, $"person {name}").Id;
    }

    /// <summary>The Client of the company with the CNPJ made from <paramref name="cnpjBase"/>; Person and Client made if missing.</summary>
    public async Task<Guid> EnsureClientAsync(string name, string cnpjBase, Guid? responsiblePartnerId, DateOnly openedOn, CancellationToken ct)
    {
        var cnpj = Cnpj(cnpjBase);
        var personId = await FindByTaxIdAsync(cnpj, ct);
        if (personId is { } p && await Db.Clients.AsNoTracking().Where(c => c.PersonId == p).Select(c => (Guid?)c.Id).FirstOrDefaultAsync(ct) is { } clientId)
        {
            return clientId;
        }

        var data = new ClientData(ClientStage.Active, openedOn, AcceptsNewMatters: true, Confidential: false, Notes: "Dados sintéticos de demonstração.",
            CustomFields: null, ResponsiblePartnerId: responsiblePartnerId);
        var created = await services.GetRequiredService<ClientService>()
            .CreateAsync(new CreateClient(personId is null ? Company(name, cnpj) : null, personId, data), Seed, ct);
        return Check(created, $"client {name}").Id;
    }

    /// <summary>
    /// The Client's Matter titled <paramref name="title"/>, made if missing. A new Matter gets its own Billing Arrangement, as in the
    /// app (ADR-0045 §2).
    /// </summary>
    /// <param name="otherReviewerId">An Other Reviewer (glossary; any active Professional): the volume seed's way to give Section Reviewers
    /// other than partners.</param>
    public async Task<Guid> EnsureMatterAsync(
        Guid clientId, string title, DateOnly openedOn, Guid? responsiblePartnerId, Guid? officeId, CancellationToken ct, Guid? otherReviewerId = null)
    {
        if (await Db.Matters.AsNoTracking().Where(m => m.ClientId == clientId && m.Title == title).Select(m => (Guid?)m.Id).FirstOrDefaultAsync(ct) is { } id)
        {
            return id;
        }

        var data = new MatterData(title, "Dados sintéticos de demonstração.", ParentMatterId: null, openedOn, Confidential: false, CustomFields: null,
            ResponsiblePartnerId: responsiblePartnerId, OfficeId: officeId, OtherReviewerIds: otherReviewerId is { } other ? [other] : null);
        var created = await services.GetRequiredService<MatterService>().CreateAsync(clientId, data, Seed, ct);
        return Check(created, $"matter {title}").Id;
    }

    /// <summary>The Person of a Client (the Payor its arrangements start with).</summary>
    public async Task<Guid> ClientPersonAsync(Guid clientId, CancellationToken ct) =>
        await Db.Clients.AsNoTracking().Where(c => c.Id == clientId).Select(c => c.PersonId).FirstAsync(ct);

    private async Task<Guid?> FindByTaxIdAsync(string taxId, CancellationToken ct) =>
        await Db.Persons.AsNoTracking().Where(p => p.TaxId == taxId && p.MergedIntoId == null).OrderBy(p => p.CreatedAt)
            .Select(p => (Guid?)p.Id).FirstOrDefaultAsync(ct);

    private static PersonData Company(string name, string cnpj) => new(PersonKind.Company, name, TaxId: cnpj,
        Addresses: [new AddressData("Avenida Paulista", "1000", "Conjunto 101", "Bela Vista", "01310100", "São Paulo", "SP", "BR", Main: true, MunicipalityCode: "3550308")]);

    /// <summary>A valid CPF from 9 digits: the check digits are whichever pair makes it valid.</summary>
    private static string Cpf(string nineDigits) =>
        Enumerable.Range(0, 100).Select(d => nineDigits + d.ToString("00", System.Globalization.CultureInfo.InvariantCulture)).First(TaxId.IsValidCpf);

    /// <summary>A valid CNPJ from 12 characters.</summary>
    private static string Cnpj(string twelve) =>
        Enumerable.Range(0, 100).Select(d => twelve + d.ToString("00", System.Globalization.CultureInfo.InvariantCulture)).First(TaxId.IsValidCnpj);

    private static T Check<T>(Outcome<T> outcome, string what) => outcome.Value is { } value && outcome.Problems.Count == 0
        ? value
        : throw new InvalidOperationException($"Demo seed: could not create {what}: " +
            string.Join("; ", outcome.Problems.Select(p => $"{p.Path} {p.Code}")) + (outcome.Stale ? " (stale)" : "") + (outcome.NotFound ? " (not found)" : ""));
}
