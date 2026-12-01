namespace LegalDesk.Modules.Legal.Contracts;

/// <summary>
/// Finding Matters for the Matter picker (docs/specs/matter-search.md): one box that understands a Matter Code
/// (<c>1023/7</c>, any separator), a client code followed by a separator (<c>1023/</c>, that Client's Matters), a CNPJ or
/// CPF, or words that start words of the Matter or its Client. Every step reads a bounded number of index entries.
/// </summary>
public interface IMatterSearch
{
    Task<MatterSearchResult> SearchAsync(MatterSearch search, CancellationToken cancellationToken);

    /// <summary>
    /// "Meus casos": active Matters where the Professional is Responsible Partner, Matter Reviewer, Requesting or Originating
    /// Professional (ADR-0051), newest opened first.
    /// </summary>
    Task<IReadOnlyList<Guid>> OfProfessionalAsync(Guid professionalId, int limit, CancellationToken cancellationToken);

    /// <summary>The picker rows of these Matters (any state), for groups that come from elsewhere (Recent, Favourites).</summary>
    Task<IReadOnlyList<MatterSearchHit>> HitsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);
}

/// <summary>
/// A search. <paramref name="Boosts"/> are id groups ranked first, in this order, after an exact code (the picker sends
/// Recent, Favourites, My Matters); they are checked against the words too, so a boosted Matter is never lost to the caps.
/// <paramref name="Limit"/> is at most 100 (a Client's Matters, "Mostrar mais"); words return at most 50.
/// <paramref name="FullTaxIds"/>: the User may search by a full CPF (<c>persons.view-tax-ids</c>); otherwise only CNPJs match.
/// </summary>
public sealed record MatterSearch(
    string? Text, Guid? ClientId = null, int Limit = 20, IReadOnlyList<IReadOnlyCollection<Guid>>? Boosts = null, bool FullTaxIds = false);

/// <summary>
/// The Matters found, best first. <paramref name="More"/>: a word matched more Matters than one keystroke reads, so the
/// picker asks for another word or a Client. <paramref name="Client"/>: the Client the text named (<c>1023/</c>), for the
/// picker's chip. <paramref name="Clients"/>: up to 5 Clients the words match, with <paramref name="ClientCount"/> (at most
/// 200 counted).
/// </summary>
public sealed record MatterSearchResult(
    IReadOnlyList<MatterSearchHit> Items, bool More, ClientSummary? Client, IReadOnlyList<ClientSummary> Clients, int ClientCount)
{
    public static readonly MatterSearchResult Empty = new([], false, null, [], 0);
}

/// <summary>A Matter found, and whether the text was its exact code.</summary>
public sealed record MatterSearchHit(MatterSummary Matter, bool ExactCode, DateOnly OpenedOn);
