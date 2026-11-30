using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;

namespace LegalDesk.Modules.Billing.Domain;

/// <summary>
/// How the platform computes a fee (ADR-0045 §8): a closed set the platform defines; Tenants name them through Fee Types and
/// never add methods (ADR-0009). Each method gets its own Spec before it bills (ADR-0014). Declared in this order on purpose:
/// lists sort by it.
/// </summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<BillingMethod>))]
public enum BillingMethod
{
    /// <summary>Hours at the Matter's rates (SISJURI Hora; LegalDesk 12 001).</summary>
    Hourly,

    /// <summary>Hours, with an overall cap on the arrangement (LegalDesk 12 002; SISJURI "Valor Limite").</summary>
    HourlyOverallCap,

    /// <summary>Hours, with a cap per invoice (LegalDesk 12 004).</summary>
    HourlyInvoiceCap,

    /// <summary>A fixed fee in instalments (LegalDesk 12 003, 005, 006; SISJURI Partido Fixo, Parcelamento).</summary>
    FixedInstalments,

    /// <summary>A fixed fee every period plus the excess of the hours over it, at its own frequency (Misto; LegalDesk 12 007).</summary>
    Mixed,

    /// <summary>The greater of the hours' value and a fixed minimum per period (Valor mínimo; SISJURI <c>EXCEDENTEFIXO = 'S'</c>).</summary>
    MinimumValue,

    /// <summary>Nothing is charged (SISJURI <c>TPCOBNCOBRAR</c>; LegalDesk 12 009).</summary>
    NoCharge,
}

/// <summary>
/// A Tenant's named kind of fee, tied to one <see cref="BillingMethod"/> (glossary: Fee Type; ADR-0045 §8). A Tenant Admin list:
/// renamed and deactivated, never deleted, and its method never changes once a Billing Arrangement uses it.
/// </summary>
public sealed class FeeType : IVersioned
{
    public const int CodeMaxLength = 10;
    public const int NameMaxLength = 100;

    private FeeType()
    {
        Code = Name = CreatedBy = UpdatedBy = "";
    }

    public Guid Id { get; private set; }

    /// <summary>Short code, unique per Tenant ignoring case (LegalDesk 12 <c>CAD_TIPOHONORARIO.CODIGO</c>).</summary>
    public string Code { get; private set; }

    /// <summary>The name in Portuguese, as the Tenant's data is kept; shown when no name is given for the User's language.</summary>
    public string Name { get; private set; }

    /// <summary>The name in English, optional.</summary>
    public string? NameEn { get; private set; }

    /// <summary>The name in Spanish, optional.</summary>
    public string? NameEs { get; private set; }

    /// <summary>The name's search key (ListText.SearchKey): lists find and sort by it ignoring case and accents.</summary>
    public string? NameSearch { get; private set; }

    public BillingMethod Method { get; private set; }

    /// <summary>An inactive Fee Type can't be chosen for a Billing Arrangement; arrangements that use it keep it.</summary>
    public bool Active { get; private set; }

    /// <summary>Where a migrated row came from (ADR-0016); null for rows created here or seeded by the platform.</summary>
    public string? LegacySource { get; private set; }

    /// <summary>The legacy primary key; with <see cref="LegacySource"/> it makes the Pre-load re-runnable.</summary>
    public string? LegacyId { get; private set; }

    public string CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string UpdatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Optimistic concurrency (ADR-0026): checked on update, incremented on every save.</summary>
    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    public static FeeType Create(FeeTypeData data, string user, DateTimeOffset now)
    {
        var type = new FeeType { Id = Guid.CreateVersion7(now), CreatedBy = user, CreatedAt = now };
        type.Update(data, user, now);
        return type;
    }

    /// <summary>Applies already-validated data (see FeeTypeService).</summary>
    public void Update(FeeTypeData data, string user, DateTimeOffset now)
    {
        Code = data.Code.Trim();
        Name = Clean(data.Name)!;
        NameEn = Clean(data.NameEn);
        NameEs = Clean(data.NameEs);
        NameSearch = ListText.SearchKey(Name);
        Method = data.Method;
        Active = data.Active;
        UpdatedBy = user;
        UpdatedAt = now;
    }

    internal void SetLegacyKey(string source, string id)
    {
        LegacySource = source;
        LegacyId = id;
    }

    private static string? Clean(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}

public sealed record FeeTypeData(string Code, string Name, string? NameEn, string? NameEs, BillingMethod Method, bool Active);
