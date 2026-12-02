using LegalDesk.Platform.Indicators.Contracts;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>
/// The currencies a User may choose in Billing (billing-methods-m3b.md §3.5; owner, 2026-12-02): an active Tenant currency whose code is
/// its ISO 4217 code, read from Indicators once per request (tens of rows: one small query, so no cache). A value a record already
/// holds stays valid on that record (a currency deactivated since, or a migrated one), so existing rows are never refused for it.
/// </summary>
internal sealed class BillingCurrencies(ICurrencies currencies)
{
    /// <summary>Not an active ISO currency of the Tenant (Indicators › Moedas).</summary>
    public const string Unknown = "currency-unknown";

    private const string Message = "Choose one of the Tenant's active currencies (ISO 4217, for example BRL or USD); a Tenant Admin activates more in Indicators.";

    private IReadOnlySet<string>? codes;

    /// <summary>
    /// The problem with <paramref name="value"/> at <paramref name="path"/>, or null when it is empty (the caller decides whether it is
    /// required), an active ISO currency, or the value the record already holds (<paramref name="kept"/>).
    /// </summary>
    public async Task<FieldProblem?> CheckAsync(string path, string? value, string? kept, CancellationToken ct)
    {
        var code = value?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(code) || string.Equals(code, kept?.Trim().ToUpperInvariant(), StringComparison.Ordinal))
        {
            return null;
        }

        codes ??= await currencies.ActiveIsoCodesAsync(ct);
        return codes.Contains(code) ? null : new FieldProblem(path, Unknown, Message, new Dictionary<string, string> { ["code"] = code.Length > 10 ? code[..10] : code });
    }
}
