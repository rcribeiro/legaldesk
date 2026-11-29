namespace LegalDesk.Modules.Legal.Domain;

/// <summary>
/// Brazilian tax IDs. CPF: 11 digits. CNPJ: 14 characters; since July 2026 the first 12 may be letters
/// (alphanumeric CNPJ, IN RFB 2.229/2024). Check digits use modulo 11 with each character worth its ASCII code
/// minus 48 (digits keep their value, A = 17). Stored without punctuation, upper case.
/// </summary>
public static class TaxId
{
    /// <summary>Removes punctuation and spaces and upper-cases letters: "12.abc.345/01de-35" → "12ABC34501DE35".</summary>
    /// <summary>
    /// A CPF (11 digits) with its first three and last two digits hidden, "***.456.789-**", for exports to people who may not see
    /// it whole (LGPD); a CNPJ or anything else unchanged.
    /// </summary>
    public static string? MaskCpf(string? taxId) =>
        taxId is { Length: 11 } cpf && cpf.All(char.IsAsciiDigit) ? $"***.{cpf[3..6]}.{cpf[6..9]}-**" : taxId;

    public static string Normalize(string value) =>
        new(value.Where(c => !char.IsWhiteSpace(c) && c is not ('.' or '-' or '/')).Select(char.ToUpperInvariant).ToArray());

    public static bool IsValidCpf(string value)
    {
        var cpf = Normalize(value);
        if (cpf.Length != 11 || !cpf.All(char.IsAsciiDigit) || cpf.Distinct().Count() == 1)
        {
            return false;
        }

        return CheckDigit(cpf[..9], 10) == cpf[9] - '0' && CheckDigit(cpf[..10], 11) == cpf[10] - '0';
    }

    public static bool IsValidCnpj(string value)
    {
        var cnpj = Normalize(value);
        if (cnpj.Length != 14 || !cnpj[..12].All(c => char.IsAsciiDigit(c) || char.IsAsciiLetterUpper(c))
            || !cnpj[12..].All(char.IsAsciiDigit) || cnpj.Distinct().Count() == 1)
        {
            return false;
        }

        return CnpjDigit(cnpj[..12]) == cnpj[12] - '0' && CnpjDigit(cnpj[..13]) == cnpj[13] - '0';
    }

    /// <summary>CPF: weights descending from <paramref name="firstWeight"/> to 2.</summary>
    private static int CheckDigit(string digits, int firstWeight)
    {
        var sum = digits.Select((c, i) => (c - '0') * (firstWeight - i)).Sum();
        var rest = sum % 11;
        return rest < 2 ? 0 : 11 - rest;
    }

    /// <summary>CNPJ: weights 2..9 repeating from the right; characters are worth ASCII − 48.</summary>
    private static int CnpjDigit(string chars)
    {
        var sum = 0;
        for (int i = chars.Length - 1, weight = 2; i >= 0; i--, weight = weight == 9 ? 2 : weight + 1)
        {
            sum += (chars[i] - '0') * weight;
        }

        var rest = sum % 11;
        return rest < 2 ? 0 : 11 - rest;
    }
}
