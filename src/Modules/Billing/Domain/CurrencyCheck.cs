namespace LegalDesk.Modules.Billing.Domain;

/// <summary>
/// Whether a migrated record's currency still waits for the firm (billing-methods-m3b.md §3.5, §6.1): the Pre-load found a legacy
/// currency with no ISO 4217 code and kept the firm's default as a placeholder. Emission refuses such an arrangement (Billing Issue
/// <c>currency-not-iso</c>) until a User picks or explicitly confirms the currency, or a Pre-load re-run finds an ISO code.
/// </summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<CurrencyCheck>))]
public enum CurrencyCheck
{
    /// <summary>Nothing to confirm (created here, or migrated with an ISO code).</summary>
    None,

    /// <summary>The Pre-load kept a placeholder: never billed until confirmed.</summary>
    Unconfirmed,

    /// <summary>A User chose or confirmed the currency: a Pre-load re-run never flags it again (ADR-0017).</summary>
    Confirmed,
}

/// <summary>The arrangement's currency fields a placeholder can sit in: each is flagged and confirmed on its own.</summary>
public enum ArrangementCurrencyField
{
    Currency,
    CapCurrency,
}
