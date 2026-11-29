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
    public static List<FieldProblem> Validate(PersonData data, string prefix = "person", Func<AddressData, bool>? needsMunicipality = null)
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

        if (!string.IsNullOrWhiteSpace(data.Email) && (data.Email.Trim().Length > 200 || !MailAddress.TryCreate(data.Email.Trim(), out _)))
        {
            Add("email", "invalid-email", "This e-mail address is not valid.");
        }

        if (data.Phone?.Trim().Length > 60)
        {
            Add("phone", "too-long", "At most 60 characters.");
        }

        var addresses = data.Addresses ?? [];
        for (var i = 0; i < addresses.Count; i++)
        {
            var a = addresses[i];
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
        if (addresses.Count > 0 && addresses.Count(a => a.Main) != 1)
        {
            Add("addresses", "one-main-address", "Exactly one address must be the main one.");
        }

        return problems;
    }
}
