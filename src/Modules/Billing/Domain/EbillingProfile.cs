using LegalDesk.Platform.Tenancy.Contracts;

namespace LegalDesk.Modules.Billing.Domain;

/// <summary>The LEDES Formats (glossary: LEDES Format; ADR-0038). Stored as text with a CHECK constraint.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<LedesFormat>))]
public enum LedesFormat
{
    Ledes1998B,
    Ledes1998BIV2,
    Ledes1998BIV5,
    LedesXml20,
    LedesXml21,
    LedesXml22,
}

/// <summary>
/// A Client's base E-billing Profile (glossary: E-billing Profile; ADR-0037 §2): whether e-billing is on, the Code Set its
/// Timekeepers pick codes from, which code types are required, and the LEDES Format. One row per Client that has one; a
/// Client without a row has e-billing off. The vendor, IDs and tax IDs join with the rest of delivery row 3, and the Billing
/// Arrangement's override with row 3b (docs/specs/ebilling.md).
/// </summary>
public sealed class EbillingProfile : IVersioned
{
    private EbillingProfile()
    {
        CreatedBy = UpdatedBy = "";
    }

    /// <summary>The Client (Legal's <c>client</c>; cross-module foreign key, ADR-0031), also the key: one Profile per Client.</summary>
    public Guid ClientId { get; private set; }

    public bool Enabled { get; private set; }

    /// <summary>Time &amp; Expense's <c>ebilling_code_set</c> (cross-module foreign key); required when enabled.</summary>
    public Guid? CodeSetId { get; private set; }

    public bool RequiresTask { get; private set; }

    public bool RequiresActivity { get; private set; }

    /// <summary>Applies to expenses, with the Expenses slice.</summary>
    public bool RequiresExpense { get; private set; }

    /// <summary>Required when enabled; written by the exporters (ADR-0038).</summary>
    public LedesFormat? Format { get; private set; }

    public string CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string UpdatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    public static EbillingProfile Create(Guid clientId, EbillingProfileData data, string user, DateTimeOffset now)
    {
        // Version 1 from the start: 0 is what a Client without a Profile reads, so a second create is stale.
        var profile = new EbillingProfile { ClientId = clientId, CreatedBy = user, CreatedAt = now, Version = 1 };
        profile.Update(data, user, now);
        return profile;
    }

    public void Update(EbillingProfileData data, string user, DateTimeOffset now)
    {
        Enabled = data.Enabled;
        CodeSetId = data.CodeSetId;
        RequiresTask = data.RequiresTask;
        RequiresActivity = data.RequiresActivity;
        RequiresExpense = data.RequiresExpense;
        Format = data.Format;
        UpdatedBy = user;
        UpdatedAt = now;
    }
}

public sealed record EbillingProfileData(bool Enabled, Guid? CodeSetId, bool RequiresTask, bool RequiresActivity, bool RequiresExpense, LedesFormat? Format);
