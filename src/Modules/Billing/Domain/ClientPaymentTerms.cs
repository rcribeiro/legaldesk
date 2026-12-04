using LegalDesk.Platform.Tenancy.Contracts;

namespace LegalDesk.Modules.Billing.Domain;

/// <summary>
/// A Client's default Payment Terms and its own due days (docs/specs/invoices.md §3.5; SISJURI <c>SSJR.CAD_CLI_DIASVENC</c>, and the
/// Client's own <c>SUGVENCNAC</c> / <c>SUGVENCINTER</c> exceptions, owner decision 2026-12-03 §7 D5). The terms are copied to each
/// Billing Arrangement created for the Client, never read at issue; the days replace the Tenant's default days, by the Invoice's
/// currency, when an Invoice's Payor has no terms (<see cref="PaymentTerms.DefaultDays"/>). <see cref="ClientId"/> references Legal's
/// client. A row exists while any of the three is set.
/// </summary>
public sealed class ClientPaymentTerms : IVersioned
{
    private ClientPaymentTerms()
    {
        UpdatedBy = "";
    }

    public Guid ClientId { get; private set; }

    /// <summary>The terms as JSON (<see cref="PaymentTermsCodec"/>); null: none.</summary>
    public string? TermsJson { get; private set; }

    public PaymentTerms? Terms => PaymentTermsCodec.Read(TermsJson);

    /// <summary>Days after issue for an Invoice in the Functional Currency without terms (SISJURI the Client's <c>SUGVENCNAC</c>); null: the Tenant's.</summary>
    public int? DaysNational { get; private set; }

    /// <summary>Days after issue for an Invoice in another currency without terms (SISJURI the Client's <c>SUGVENCINTER</c>); null: the Tenant's.</summary>
    public int? DaysForeign { get; private set; }

    /// <summary>Where a migrated row came from (ADR-0016); cleared when a User changes it, so a re-run of the Pre-load leaves it alone.</summary>
    public string? LegacySource { get; private set; }

    public string UpdatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public int Version { get; private set; }

    /// <summary>Nothing set: the row is removed.</summary>
    public bool Empty => TermsJson is null && DaysNational is null && DaysForeign is null;

    void IVersioned.IncrementVersion() => Version++;

    public static ClientPaymentTerms Create(
        Guid clientId, PaymentTerms? terms, int? daysNational, int? daysForeign, string user, DateTimeOffset now, string? legacySource = null) =>
        new()
        {
            ClientId = clientId,
            TermsJson = PaymentTermsCodec.Write(terms),
            DaysNational = daysNational,
            DaysForeign = daysForeign,
            LegacySource = legacySource,
            UpdatedBy = user,
            UpdatedAt = now,
        };

    public void Change(PaymentTerms? terms, int? daysNational, int? daysForeign, string user, DateTimeOffset now)
    {
        if (!PaymentTermsCodec.Same(TermsJson, terms))
        {
            TermsJson = PaymentTermsCodec.Write(terms);
        }

        DaysNational = daysNational;
        DaysForeign = daysForeign;
        LegacySource = null;
        UpdatedBy = user;
        UpdatedAt = now;
    }

    /// <summary>
    /// The Pre-load's values (ADR-0017: the legacy is authoritative until the Cutover, unless a User changed them); true when changed.
    /// Terms are compared as values: PostgreSQL's jsonb hands back its own text.
    /// </summary>
    public bool ApplyLegacy(string source, PaymentTerms? terms, int? daysNational, int? daysForeign, string user, DateTimeOffset now)
    {
        if (LegacySource == source && PaymentTermsCodec.Same(TermsJson, terms) && DaysNational == daysNational && DaysForeign == daysForeign)
        {
            return false;
        }

        if (!PaymentTermsCodec.Same(TermsJson, terms))
        {
            TermsJson = PaymentTermsCodec.Write(terms);
        }

        DaysNational = daysNational;
        DaysForeign = daysForeign;
        LegacySource = source;
        UpdatedBy = user;
        UpdatedAt = now;
        return true;
    }
}
