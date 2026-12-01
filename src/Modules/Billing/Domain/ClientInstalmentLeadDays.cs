using LegalDesk.Platform.Tenancy.Contracts;

namespace LegalDesk.Modules.Billing.Domain;

/// <summary>
/// A Client's own instalment lead days (prebill-emission.md §3.4 step 5; SISJURI's per-Client values of <c>SUGVENCNAC</c> /
/// <c>SUGVENCINTER</c>, <c>CAD_FN_PREFERENCIA(…, COD_CLIENTE, …)</c>, OBJ:463-470): how many days before its due date an instalment of
/// this Client's arrangements is billed, national and in a foreign currency. Null: the Tenant Setting applies. <see cref="ClientId"/>
/// references Legal's client.
/// </summary>
public sealed class ClientInstalmentLeadDays : IVersioned
{
    public const int MaxDays = 365;

    private ClientInstalmentLeadDays()
    {
        UpdatedBy = "";
    }

    public Guid ClientId { get; private set; }

    /// <summary>Days before the due date, for an arrangement in the national currency (null: the Tenant Setting).</summary>
    public int? LeadDays { get; private set; }

    /// <summary>Days before the due date, for an arrangement in a foreign currency (null: the Tenant Setting).</summary>
    public int? LeadDaysForeign { get; private set; }

    /// <summary>Where a migrated row came from (ADR-0016); cleared when a User changes it, so a re-run of the Pre-load leaves it alone.</summary>
    public string? LegacySource { get; private set; }

    public string UpdatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    public static ClientInstalmentLeadDays Create(Guid clientId, int? leadDays, int? leadDaysForeign, string user, DateTimeOffset now) =>
        new() { ClientId = clientId, LeadDays = leadDays, LeadDaysForeign = leadDaysForeign, UpdatedBy = user, UpdatedAt = now };

    public bool Empty => LeadDays is null && LeadDaysForeign is null;

    public void Change(int? leadDays, int? leadDaysForeign, string user, DateTimeOffset now)
    {
        LeadDays = leadDays;
        LeadDaysForeign = leadDaysForeign;
        LegacySource = null;
        UpdatedBy = user;
        UpdatedAt = now;
    }

    /// <summary>The Pre-load's values (ADR-0017: the legacy is authoritative until the Cutover, unless a User changed them).</summary>
    public bool ApplyLegacy(string source, int? leadDays, int? leadDaysForeign, string user, DateTimeOffset now)
    {
        if (LegacySource == source && LeadDays == leadDays && LeadDaysForeign == leadDaysForeign)
        {
            return false;
        }

        LeadDays = leadDays;
        LeadDaysForeign = leadDaysForeign;
        LegacySource = source;
        UpdatedBy = user;
        UpdatedAt = now;
        return true;
    }

    /// <summary>The days that apply to an arrangement: this Client's, else the Tenant's.</summary>
    public static int Resolve(ClientInstalmentLeadDays? client, bool foreign, int tenantDays) =>
        (foreign ? client?.LeadDaysForeign : client?.LeadDays) ?? tenantDays;
}
