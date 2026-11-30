namespace LegalDesk.Modules.Legal.Domain;

/// <summary>
/// One Person merged into another (ADR-0028): who, when, and the merged Person's identity as it was, so the history shows
/// what came from where. Merges can't be undone; this record is never edited.
/// </summary>
public sealed class PersonMerge
{
    private PersonMerge()
    {
        MergedBy = MergedIdentity = "";
    }

    public Guid Id { get; private set; }
    public Guid KeptPersonId { get; private set; }
    public Guid MergedPersonId { get; private set; }
    public string MergedBy { get; private set; }
    public DateTimeOffset MergedAt { get; private set; }

    /// <summary>The merged Person's identity and addresses before the merge, as JSON (the Tenant's own data).</summary>
    public string MergedIdentity { get; private set; }

    internal static PersonMerge Record(Person kept, Person merged, string user, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        KeptPersonId = kept.Id,
        MergedPersonId = merged.Id,
        MergedBy = user,
        MergedAt = now,
        MergedIdentity = System.Text.Json.JsonSerializer.Serialize(new
        {
            merged.Kind,
            merged.Name,
            merged.TradeName,
            merged.TaxId,
            merged.StateRegistration,
            merged.MunicipalRegistration,
            merged.Email,
            merged.Phone,
            merged.LegacySource,
            merged.LegacyId,
            Addresses = merged.Addresses.Select(a => new { a.Id, a.Street, a.Number, a.Complement, a.District, a.PostalCode, a.City, a.State, a.MunicipalityCode, a.Country, a.Main, a.LegacyId, a.Label, a.ArchivedAt }),
            Emails = merged.Emails.Select(e => new { e.Id, e.Address, e.Label, e.Main, e.ArchivedAt }),
            Phones = merged.Phones.Select(p => new { p.Id, p.Number, p.Kind, p.WhatsApp, p.Label, p.Main, p.ArchivedAt }),
            SocialProfiles = merged.SocialProfiles.Select(p => new { p.Id, p.Network, p.Handle, p.Label, p.Main, p.ArchivedAt }),
        }, Json),
    };

    /// <summary>Accented text as it is (not \u escapes), so the stored JSON reads the same on PostgreSQL and Oracle.</summary>
    private static readonly System.Text.Json.JsonSerializerOptions Json =
        new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All) };
}
