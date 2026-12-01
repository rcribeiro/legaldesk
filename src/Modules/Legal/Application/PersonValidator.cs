using System.Net.Mail;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Platform.Localities.Contracts;

namespace LegalDesk.Modules.Legal.Application;

/// <summary>
/// The rules for a Person's identity (docs/specs/clients-and-matters.md). Uniqueness, and whether a Municipality code exists
/// (<see cref="AddressRules"/>), are checked by the caller.
/// </summary>
internal static class PersonValidator
{
    /// <param name="needsMunicipality">
    /// Which Brazilian addresses must have a Municipality (ADR-0032). Every one by default; callers exempt the addresses they
    /// keep unchanged (<see cref="AddressRules.NeedsMunicipality"/>), so a migrated address that matched none stays editable.
    /// </param>
    /// <param name="saved">
    /// The Person as saved, when editing: a Contact Point it already has, unchanged, is not checked again for its format, so a
    /// migrated value stays editable until someone changes it (ADR-0028).
    /// </param>
    /// <param name="taxIdOptional">
    /// A Person that is only an Invoice Contact needs no CPF/CNPJ (ADR-0035 §7; LegalDesk 12 keeps <c>CAD_PESSOA.CNPJCPF</c>
    /// nullable): a blank one is accepted, a typed one is still checked. Roles that need it (Client, and the Payor through
    /// Billing's warning) ask for it themselves.
    /// </param>
    public static List<FieldProblem> Validate(
        PersonData data, string prefix = "person", Func<AddressData, bool>? needsMunicipality = null, Person? saved = null, bool taxIdOptional = false)
    {
        var problems = new List<FieldProblem>();
        void Add(string field, string code, string message) => problems.Add(new($"{prefix}.{field}", code, message));

        if (string.IsNullOrWhiteSpace(data.Name))
        {
            Add("name", "required", "The name is required.");
        }
        else if (data.Name.Trim().Length > 255)
        {
            Add("name", "too-long", "At most 255 characters.");
        }

        if (data.TradeName?.Trim().Length > 200)
        {
            Add("tradeName", "too-long", "At most 200 characters.");
        }

        switch (data.Kind)
        {
            case PersonKind.Individual or PersonKind.Company when taxIdOptional && string.IsNullOrWhiteSpace(data.TaxId):
                break;
            case PersonKind.Individual when string.IsNullOrWhiteSpace(data.TaxId):
                Add("taxId", "required", "The CPF is required.");
                break;
            case PersonKind.Individual when !TaxId.IsValidCpf(data.TaxId):
                Add("taxId", "invalid-cpf", "This CPF is not valid.");
                break;
            case PersonKind.Company when string.IsNullOrWhiteSpace(data.TaxId):
                Add("taxId", "required", "The CNPJ is required.");
                break;
            case PersonKind.Company when !TaxId.IsValidCnpj(data.TaxId):
                Add("taxId", "invalid-cnpj", "This CNPJ is not valid.");
                break;
        }

        if (data.StateRegistration?.Trim().Length > 30)
        {
            Add("stateRegistration", "too-long", "At most 30 characters.");
        }

        if (data.MunicipalRegistration?.Trim().Length > 30)
        {
            Add("municipalRegistration", "too-long", "At most 30 characters.");
        }

        if (data.Emails is null && !IsValidEmail(data.Email))
        {
            Add("email", "invalid-email", "This e-mail address is not valid.");
        }

        if (data.Phones is null && data.Phone?.Trim().Length > 60)
        {
            Add("phone", "too-long", "At most 60 characters.");
        }

        ContactPointRules.Validate(data, saved, Add);

        var addresses = data.Addresses ?? [];
        for (var i = 0; i < addresses.Count; i++)
        {
            var a = addresses[i];
            if (a.Archived)
            {
                // An archived address is kept as it was saved; it is checked again when restored.
                ContactPointRules.NotSaved($"addresses[{i}]", a, saved?.Addresses, (f, c, m) => Add(f, c, m));
                continue;
            }

            if (a.Label?.Trim().Length > 60)
            {
                Add($"addresses[{i}].label", "too-long", "At most 60 characters.");
            }
            if (string.IsNullOrWhiteSpace(a.Street))
            {
                Add($"addresses[{i}].street", "required", "The street is required.");
            }

            if (!string.IsNullOrWhiteSpace(a.Country) && (a.Country.Trim().Length != 2 || !a.Country.Trim().All(char.IsAsciiLetter)))
            {
                Add($"addresses[{i}].country", "invalid-country", "Use the two-letter country code, e.g. BR.");
            }
            else if (AddressRules.IsBrazilian(a))
            {
                if (!string.IsNullOrWhiteSpace(a.MunicipalityCode) && !LocalityNames.IsMunicipalityCode(a.MunicipalityCode.Trim()))
                {
                    Add($"addresses[{i}].municipalityCode", "invalid-municipality", "Use the Municipality's 7-digit IBGE code.");
                }
                else if (string.IsNullOrWhiteSpace(a.MunicipalityCode) && (needsMunicipality?.Invoke(a) ?? true))
                {
                    Add($"addresses[{i}].municipalityCode", "required", "Choose the Municipality.");
                }
            }
        }
        if (addresses.Any(a => !a.Archived) && addresses.Count(a => a.Main && !a.Archived) != 1)
        {
            Add("addresses", "one-main-address", "Exactly one address must be the main one.");
        }

        return problems;
    }

    public static bool IsValidEmail(string? email) =>
        string.IsNullOrWhiteSpace(email) || (email.Trim().Length <= 200 && MailAddress.TryCreate(email.Trim(), out _));
}
