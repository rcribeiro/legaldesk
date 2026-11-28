using System.Text.RegularExpressions;

namespace LegalDesk.Platform.Tenancy.Contracts;

/// <summary>Maps a Tenant slug to its PostgreSQL schema name (ADR-0002).</summary>
public static partial class TenantSchema
{
    public const string Prefix = "tenant_";

    [GeneratedRegex("^[a-z][a-z0-9_]{1,40}$")]
    private static partial Regex SlugPattern();

    public static bool IsValidSlug(string slug) => SlugPattern().IsMatch(slug);

    public static string ForSlug(string slug) =>
        IsValidSlug(slug)
            ? Prefix + slug
            : throw new ArgumentException($"Invalid Tenant slug '{slug}'.", nameof(slug));
}
