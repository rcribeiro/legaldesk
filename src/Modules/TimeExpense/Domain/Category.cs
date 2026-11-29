using LegalDesk.Platform.Tenancy.Contracts;

namespace LegalDesk.Modules.TimeExpense.Domain;

/// <summary>
/// The seniority class of a Professional, e.g. Partner, Associate, Paralegal (glossary: Category). A Tenant Admin list.
/// Rate tables (Billing) give an hourly value per Category; nothing about money lives here.
/// </summary>
public sealed class Category : IVersioned
{
    public const int CodeMaxLength = 10;
    public const int NameMaxLength = 100;

    private Category()
    {
        Code = Name = CreatedBy = UpdatedBy = "";
    }

    public Guid Id { get; private set; }

    /// <summary>Short code shown in rate tables (LegalDesk 12 <c>SIGLA</c>); unique per Tenant.</summary>
    public string Code { get; private set; }

    public string Name { get; private set; }

    /// <summary>An inactive Category can't be chosen for a new Professional Period; existing periods keep it.</summary>
    public bool Active { get; private set; }

    /// <summary>
    /// Daily Hour Limit (glossary): the most minutes a Professional of this Category records on one calendar day, e.g. 360 for
    /// trainees (LegalDesk 12 <c>LIMITE_HORAS</c>, in hours). Null means only the 24-hour day applies. Read through the
    /// Professional Period of the entry's month (ADR-0044).
    /// </summary>
    public int? DailyLimitMinutes { get; private set; }

    /// <summary>Where a migrated row came from (ADR-0016), e.g. <c>ldesk.cad_categoria</c>; null for rows created here.</summary>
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

    public static Category Create(CategoryData data, string user, DateTimeOffset now)
    {
        var category = new Category { Id = Guid.CreateVersion7(now), CreatedBy = user, CreatedAt = now };
        category.Update(data, user, now);
        return category;
    }

    public void Update(CategoryData data, string user, DateTimeOffset now)
    {
        Code = data.Code.Trim();
        Name = data.Name.Trim();
        Active = data.Active;
        DailyLimitMinutes = data.DailyLimitMinutes;
        UpdatedBy = user;
        UpdatedAt = now;
    }

    internal void SetLegacyKey(string source, string id)
    {
        LegacySource = source;
        LegacyId = id;
    }
}

public sealed record CategoryData(string Code, string Name, bool Active, int? DailyLimitMinutes = null);
