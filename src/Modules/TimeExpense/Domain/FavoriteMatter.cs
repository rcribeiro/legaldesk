namespace LegalDesk.Modules.TimeExpense.Domain;

/// <summary>
/// A Matter a Professional starred, listed under Favoritos in the Matter picker (docs/specs/matter-search.md; LegalDesk 12
/// <c>FAT_CASO_FAVORITO</c>). The favourites belong to the Professional whose time is recorded, not to the signed-in User.
/// </summary>
public sealed class FavoriteMatter(Guid professionalId, Guid matterId, DateTimeOffset createdAt)
{
    /// <summary>At most this many favourites per Professional.</summary>
    public const int MaxPerProfessional = 100;

    public Guid ProfessionalId { get; private set; } = professionalId;

    /// <summary>References Legal's <c>matter</c> (a cross-module foreign key, ADR-0031).</summary>
    public Guid MatterId { get; private set; } = matterId;

    public DateTimeOffset CreatedAt { get; private set; } = createdAt;

    /// <summary>Where a migrated row came from (ADR-0016); null for favourites starred here.</summary>
    public string? LegacySource { get; private set; }

    public string? LegacyId { get; private set; }

    internal void SetLegacyKey(string source, string id)
    {
        LegacySource = source;
        LegacyId = id;
    }
}
