using LegalDesk.Platform.Tenancy.Contracts;

namespace LegalDesk.Modules.Billing.Domain;

/// <summary>
/// A Client's default Payment Terms (docs/specs/invoices.md §3.5; SISJURI <c>SSJR.CAD_CLI_DIASVENC</c>, and the Client's own
/// <c>SUGVENCNAC</c> exception): copied to each Billing Arrangement created for the Client, never read at issue. <see cref="ClientId"/>
/// references Legal's client.
/// </summary>
public sealed class ClientPaymentTerms : IVersioned
{
    private ClientPaymentTerms()
    {
        TermsJson = UpdatedBy = "";
    }

    public Guid ClientId { get; private set; }

    /// <summary>The terms as JSON (<see cref="PaymentTermsCodec"/>).</summary>
    public string TermsJson { get; private set; }

    public PaymentTerms Terms => PaymentTermsCodec.Read(TermsJson)!;

    /// <summary>Where a migrated row came from (ADR-0016); cleared when a User changes it, so a re-run of the Pre-load leaves it alone.</summary>
    public string? LegacySource { get; private set; }

    public string UpdatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    public static ClientPaymentTerms Create(Guid clientId, PaymentTerms terms, string user, DateTimeOffset now, string? legacySource = null) =>
        new() { ClientId = clientId, TermsJson = PaymentTermsCodec.Write(terms)!, LegacySource = legacySource, UpdatedBy = user, UpdatedAt = now };

    public void Change(PaymentTerms terms, string user, DateTimeOffset now)
    {
        TermsJson = PaymentTermsCodec.Write(terms)!;
        LegacySource = null;
        UpdatedBy = user;
        UpdatedAt = now;
    }

    /// <summary>The Pre-load's terms (ADR-0017: the legacy is authoritative until the Cutover, unless a User changed them); true when changed.</summary>
    public bool ApplyLegacy(string source, PaymentTerms terms, string user, DateTimeOffset now)
    {
        var json = PaymentTermsCodec.Write(terms)!;
        if (LegacySource == source && TermsJson == json)
        {
            return false;
        }

        TermsJson = json;
        LegacySource = source;
        UpdatedBy = user;
        UpdatedAt = now;
        return true;
    }
}
