namespace LegalDesk.Platform.Identity.Domain;

/// <summary>
/// The Tenant's access version stamp: one row, incremented in the same transaction as every change to Profiles, their
/// Permissions, Users' Profiles or a User's Active Profile (<c>IdentityDbContext.SaveChangesAsync</c>). Resolved access is
/// cached across requests under this number (<c>AccessResolver</c>), so the first request after a change, on any API
/// instance, resolves again: a revoked Permission is refused at once.
/// </summary>
public sealed class AccessGeneration
{
    /// <summary>The only row's key.</summary>
    public const int RowId = 1;

    public int Id { get; private set; } = RowId;

    public long Value { get; private set; }
}
