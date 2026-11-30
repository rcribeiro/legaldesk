namespace LegalDesk.Modules.Legal.Domain;

/// <summary>
/// A word of a Matter (its title, number or Matter Code) the picker finds it by (docs/specs/matter-search.md). Written by
/// the application in the same transaction as the Matter (LegalDbContext), never by triggers (ADR-0003).
/// </summary>
public sealed class MatterSearchTerm(Guid matterId, string term, Guid clientId, string source)
{
    public const string Title = "title";
    public const string Code = "code";

    public Guid MatterId { get; private set; } = matterId;
    public string Term { get; private set; } = term;

    /// <summary>The Matter's Client, so a search narrowed to a Client stays inside the term index.</summary>
    public Guid ClientId { get; private set; } = clientId;

    /// <summary><see cref="Title"/> or <see cref="Code"/>: ranking prefers Matters whose title has every word.</summary>
    public string Source { get; private set; } = source;

    internal void SetSource(string source) => Source = source;
}

/// <summary>
/// A word of a Client (its Person's name and trade name, its code). Client words live apart from Matter words so that
/// renaming a Person rewrites a few rows, never every Matter of the Client.
/// </summary>
public sealed class ClientSearchTerm(Guid clientId, string term)
{
    public Guid ClientId { get; private set; } = clientId;
    public string Term { get; private set; } = term;
}
