using System.Text.RegularExpressions;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Modules.Legal.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Legal.Application;

/// <summary>
/// The Matter picker's search (docs/specs/matter-search.md, "The query, and why it stays fast"). Every query is an index
/// range scan or a primary-key lookup with a fixed upper bound, so the work per keystroke does not grow with the number of
/// Matters, only with how common the typed prefix is, and that is capped.
/// </summary>
internal sealed partial class MatterSearchService(LegalDbContext db) : IMatterSearch
{
    /// <summary>Matter ids read per word before the picker says "type another word" (spec: 2,000).</summary>
    internal const int CandidateCap = 2_000;

    /// <summary>Words of a search used at most (the picker's rule; docs/specs/matter-search.md).</summary>
    private const int MaxWords = 5;

    /// <summary>Clients read per word (spec: 200); their Matters count towards <see cref="CandidateCap"/>.</summary>
    internal const int ClientCap = 200;

    /// <summary>Raw term rows read per word: a Matter may have two words with the same prefix (TRABALHO, TRABALHISTA).</summary>
    private const int RawTermCap = CandidateCap * 2;

    /// <summary>At most this many Matters are returned for words (the picker shows 20).</summary>
    internal const int WordResultCap = 50;

    /// <summary>Persons read for a CNPJ root (a group's branches) or CPF.</summary>
    private const int TaxIdPersonCap = 50;

    private const int InListChunk = 1_000; // Oracle allows at most 1,000 values in an IN list

    public async Task<MatterSearchResult> SearchAsync(MatterSearch search, CancellationToken ct)
    {
        var text = search.Text?.Trim() ?? "";
        var limit = Math.Clamp(search.Limit, 1, 100);
        var boosts = search.Boosts ?? [];
        if (text.Length == 0)
        {
            return search.ClientId is { } only ? await ClientMattersAsync(only, limit, boosts, ct) : MatterSearchResult.Empty;
        }

        // A whole Matter Code in the Tenant's format, typed with any separator: one probe of the unique code_key index.
        if (MatterCodeFormat.Key(text) is { Length: > 0 } key && key.Any(char.IsAsciiDigit) && !EndsWithSeparator(text)
            && await HitQuery(db.Matters.AsNoTracking().Where(m => m.CodeKey == key && m.Active && (search.ClientId == null || m.ClientId == search.ClientId)))
                .FirstOrDefaultAsync(ct) is { } byCode)
        {
            return new MatterSearchResult([byCode with { ExactCode = true }], false, null, [], 0);
        }

        if (CodePattern().Match(text) is { Success: true } code && await ClientByCodeAsync(code.Groups["client"].Value, ct) is { } client
            && (search.ClientId is null || search.ClientId == client.Id))
        {
            var number = code.Groups["number"].Value;
            if (number.Length == 0)
            {
                return await ClientMattersAsync(client.Id, limit, boosts, ct);
            }

            if (await ExactMatterAsync(client.Id, number, ct) is { } exact)
            {
                return new MatterSearchResult([exact], false, null, [], 0);
            }
        }

        // A CPF finds a Client only for those who may see CPFs (persons.view-tax-ids, LGPD); a CNPJ is public company data.
        if (TaxIdPrefix(text) is { } taxId && await ByTaxIdAsync(taxId, search.ClientId, limit, boosts, search.FullTaxIds, ct) is { Items.Count: > 0 } byTaxId)
        {
            return byTaxId;
        }

        var words = SearchTerms.OfQuery(text);
        return words.Count == 0 ? MatterSearchResult.Empty : await ByWordsAsync(words, search.ClientId, Math.Min(limit, WordResultCap), boosts, ct);
    }

    /// <summary>
    /// The Matters list's search box (walkthrough I-06, docs/specs/matter-search.md "The Matters list's search box"): the picker's
    /// matching as a filter, so the list keeps its sort, status counts and paging. In order: a whole Matter Code (the unique
    /// <c>code_key</c> index); a client code and separator, with or without the Matter number; a CNPJ, or a CPF when
    /// <paramref name="fullTaxIds"/> (persons.view-tax-ids, as the picker), punctuated or not; else up to five words of two
    /// characters or more, each starting a word of the Matter or of its Client. Each word is measured with capped probes. A narrow
    /// word filters by the UNION of the Matters its terms find and the Matters of the Clients its terms find. When every word is
    /// broad (a common surname), the list is bounded by a seed set of the least common word's first matches and says so
    /// (<see cref="MatterListFilter.Partial"/>); with <paramref name="exact"/> (the export, written in the worker) every match is
    /// kept. The work per request never grows with the Tenant; the list is never refused for a common word.
    /// </summary>
    internal static async Task<MatterListFilter> WhereMatchesAsync(LegalDbContext db, IQueryable<Matter> query, string search, bool fullTaxIds, bool exact, CancellationToken ct)
    {
        var text = search.Trim();
        if (text.Length == 0)
        {
            return new(query, false, false);
        }

        if (MatterCodeFormat.Key(text) is { Length: > 0 } key && key.Any(char.IsAsciiDigit) && !EndsWithSeparator(text)
            && await db.Matters.AsNoTracking().AnyAsync(m => m.CodeKey == key, ct))
        {
            return new(query.Where(m => m.CodeKey == key), false, false);
        }

        if (CodePattern().Match(text) is { Success: true } code)
        {
            var clientCode = code.Groups["client"].Value;
            var upperCode = clientCode.ToUpperInvariant();
            var clientId = await db.Clients.AsNoTracking().Where(c => c.Code == clientCode || c.Code == upperCode).Select(c => (Guid?)c.Id).FirstOrDefaultAsync(ct);
            if (clientId is { } client)
            {
                var number = code.Groups["number"].Value;
                if (number.Length == 0)
                {
                    return new(query.Where(m => m.ClientId == client), false, false);
                }

                var candidates = new[] { number, number.ToUpperInvariant(), number.TrimStart('0') }.Where(n => n.Length > 0).Distinct().ToList();
                if (await db.Matters.AsNoTracking().AnyAsync(m => m.ClientId == client && candidates.Contains(m.Number), ct))
                {
                    return new(query.Where(m => m.ClientId == client && candidates.Contains(m.Number)), false, false);
                }
            }
        }

        if (TaxIdPrefix(text) is { } taxId)
        {
            var upper = SearchTerms.UpperBound(taxId);
            var persons = await db.Persons.AsNoTracking()
                .Where(p => string.Compare(p.TaxId, taxId) >= 0 && string.Compare(p.TaxId, upper) < 0 && p.TaxId!.StartsWith(taxId) && p.MergedIntoId == null
                    && (fullTaxIds || p.Kind != PersonKind.Individual)) // no CPF match without persons.view-tax-ids (LGPD)
                .Select(p => p.Id).Take(TaxIdPersonCap).ToListAsync(ct);
            var clients = persons.Count == 0 ? [] : await db.Clients.AsNoTracking().Where(c => persons.Contains(c.PersonId)).Select(c => c.Id).Take(ClientCap).ToListAsync(ct);
            if (clients.Count > 0)
            {
                return new(query.Where(m => clients.Contains(m.ClientId)), false, false);
            }
        }

        var words = SearchTerms.OfQuery(text).Where(w => w.Length >= 2).Take(MaxWords).ToList();
        if (words.Count == 0)
        {
            return new(query, false, false); // single letters only: no filter (a word needs two characters)
        }

        // Each word measured first, every probe capped: at most RawTermCap + 1 Matter terms, ClientCap + 1 Clients and
        // CandidateCap + 1 Matters of those Clients read per word, however large the Tenant.
        var measured = new List<(string Word, string Upper, int Terms, bool Narrow)>();
        foreach (var word in words)
        {
            var upper = SearchTerms.UpperBound(word);
            var terms = await db.MatterSearchTerms.AsNoTracking().Where(t => string.Compare(t.Term, word) >= 0 && string.Compare(t.Term, upper) < 0)
                .Select(t => t.MatterId).Take(RawTermCap + 1).CountAsync(ct);
            var narrow = terms <= RawTermCap;
            if (narrow)
            {
                var clientIds = db.ClientSearchTerms.Where(t => string.Compare(t.Term, word) >= 0 && string.Compare(t.Term, upper) < 0).Select(t => t.ClientId);
                var clients = await clientIds.Distinct().Take(ClientCap + 1).CountAsync(ct);
                narrow = clients <= ClientCap
                    && (clients == 0 || await db.Matters.AsNoTracking().Where(m => clientIds.Contains(m.ClientId)).Select(m => m.Id).Take(CandidateCap + 1).CountAsync(ct) <= CandidateCap);
            }

            measured.Add((word, upper, terms, narrow));
        }

        // A narrow word: the Matters its terms find and the Matters of the Clients its terms find, both already counted within the
        // caps (a UNION of index ranges). With one narrow word the whole filter is bounded by it, so any broad word is an EXISTS
        // probe over at most RawTermCap + CandidateCap Matters.
        foreach (var (word, upper, _, _) in measured.Where(w => w.Narrow))
        {
            var ofMatters = db.MatterSearchTerms.Where(t => string.Compare(t.Term, word) >= 0 && string.Compare(t.Term, upper) < 0).Select(t => t.MatterId);
            var clientIds = db.ClientSearchTerms.Where(t => string.Compare(t.Term, word) >= 0 && string.Compare(t.Term, upper) < 0).Select(t => t.ClientId);
            var ofClients = db.Matters.Where(x => clientIds.Contains(x.ClientId)).Select(x => x.Id);
            var ids = ofMatters.Union(ofClients);
            query = query.Where(m => ids.Contains(m.Id));
        }

        var broad = measured.Where(w => !w.Narrow).ToList();
        if (broad.Count == 0)
        {
            return new(query, false, false);
        }

        // Every word broad (a common surname alone, "silva santos"): unless the caller needs every match (the export, written in
        // the worker), the least common word seeds a bounded set (its first RawTermCap Matter terms and the first CandidateCap
        // Matters of its first ClientCap Clients, in index order) and the list says it shows part of the matches.
        var partial = false;
        if (!exact && measured.All(w => !w.Narrow))
        {
            var (word, upper, _, _) = broad.OrderBy(w => w.Terms).First();
            var ofMatters = db.MatterSearchTerms.Where(t => string.Compare(t.Term, word) >= 0 && string.Compare(t.Term, upper) < 0)
                .OrderBy(t => t.Term).ThenBy(t => t.MatterId).Select(t => t.MatterId).Take(RawTermCap);
            var clientIds = db.ClientSearchTerms.Where(t => string.Compare(t.Term, word) >= 0 && string.Compare(t.Term, upper) < 0)
                .OrderBy(t => t.Term).ThenBy(t => t.ClientId).Select(t => t.ClientId).Take(ClientCap);
            // Each Client gives its first Matters by id (a LATERAL / CROSS APPLY over matter(client_id, id)), CandidateCap shared out
            // among them and at least 10 each: never all the Matters of a Client with thousands, always the same ones.
            var seedClients = await clientIds.CountAsync(ct);
            var perClient = Math.Max(10, CandidateCap / Math.Max(1, seedClients));
            var ofClients = clientIds.SelectMany(c => db.Matters.Where(x => x.ClientId == c).OrderBy(x => x.Id).Select(x => x.Id).Take(perClient));
            var seed = ofMatters.Union(ofClients);
            query = query.Where(m => seed.Contains(m.Id));
            partial = true;
        }

        foreach (var (word, upper, _, _) in broad)
        {
            // Probed per Matter of the bounded set on the primary key (matter_id, term) and on the Client's terms.
            query = query.Where(m => db.MatterSearchTerms.Any(t => t.MatterId == m.Id && string.Compare(t.Term, word) >= 0 && string.Compare(t.Term, upper) < 0)
                || db.ClientSearchTerms.Any(t => t.ClientId == m.ClientId && string.Compare(t.Term, word) >= 0 && string.Compare(t.Term, upper) < 0));
        }

        return new(query, partial, true);
    }

    private static bool EndsWithSeparator(string text) => text[^1] is '/' or '-' or '.' or '_';

    /// <summary>A client code, a separator (/ - .) and an optional Matter number: <c>1023/7</c>, <c>1023-7</c>, <c>1023/</c>.</summary>
    [GeneratedRegex(@"^(?<client>[\p{L}\p{N}]+)\s*[/\-.]\s*(?<number>[\p{L}\p{N}]*)$", RegexOptions.CultureInvariant)]
    private static partial Regex CodePattern();

    private async Task<ClientSummary?> ClientByCodeAsync(string code, CancellationToken ct)
    {
        var upper = code.ToUpperInvariant();
        var found = await db.Clients.AsNoTracking().Where(c => c.Code == code || c.Code == upper)
            .Select(c => new ClientSummary(c.Id, c.Code, c.Person.Name, c.PersonId)).FirstOrDefaultAsync(ct);
        return found;
    }

    private async Task<MatterSearchHit?> ExactMatterAsync(Guid clientId, string number, CancellationToken ct)
    {
        // Typed with or without leading zeros: "007" finds number 7 and "7" finds a migrated "007" only when typed so.
        var candidates = new[] { number, number.ToUpperInvariant(), number.TrimStart('0') }.Where(n => n.Length > 0).Distinct().ToList();
        // One query: the Matter and what the picker shows of it.
        var hit = await HitQuery(db.Matters.AsNoTracking().Where(m => m.ClientId == clientId && m.Active && candidates.Contains(m.Number))).FirstOrDefaultAsync(ct);
        return hit is null ? null : hit with { ExactCode = true };
    }

    /// <summary>A Client's Matters for the chip: boosted ones first, then by Matter number, highest first.</summary>
    private async Task<MatterSearchResult> ClientMattersAsync(Guid clientId, int limit, IReadOnlyList<IReadOnlyCollection<Guid>> boosts, CancellationToken ct)
    {
        var client = await db.Clients.AsNoTracking().Where(c => c.Id == clientId).Select(c => new ClientSummary(c.Id, c.Code, c.Person.Name, c.PersonId)).FirstOrDefaultAsync(ct);
        if (client is null)
        {
            return MatterSearchResult.Empty;
        }

        var boosted = boosts.SelectMany(b => b).Distinct().ToList();
        var ids = new List<Guid>();
        foreach (var chunk in boosted.Chunk(InListChunk))
        {
            ids.AddRange(await db.Matters.AsNoTracking().Where(m => m.ClientId == clientId && m.Active && chunk.Contains(m.Id)).Select(m => m.Id).ToListAsync(ct));
        }

        // The Client's Matters, highest number first: a backward range scan of matter(client_id, number_sort) that stops at the
        // page, the same order on both databases, with no sort of a Client's whole set however large.
        ids.AddRange(await db.Matters.AsNoTracking().Where(m => m.ClientId == clientId && m.Active)
            .OrderByDescending(m => m.NumberSort).Select(m => m.Id).Take(limit + ids.Count).ToListAsync(ct));
        var tiers = Tiers(boosts);
        var order = ids.Distinct().Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);
        var hits = (await HitsAsync(order.Keys.ToList(), ct))
            .OrderBy(h => tiers.GetValueOrDefault(h.Matter.Id, int.MaxValue))
            .ThenBy(h => order[h.Matter.Id])
            .Take(limit).ToList();
        return new MatterSearchResult(hits, false, client, [], 0);
    }

    /// <summary>
    /// The CNPJ root (8 characters), full CNPJ (14) or CPF (11) typed, without punctuation; null when the text isn't one. A
    /// plain word of letters is never a tax ID, even of the right length (alphanumeric CNPJs start with digits).
    /// </summary>
    internal static string? TaxIdPrefix(string text)
    {
        if (!text.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '/' or '-' or ' '))
        {
            return null;
        }

        var normalized = TaxId.Normalize(text);
        return normalized.Length is 8 or 11 or 14 && normalized.Count(char.IsAsciiDigit) >= 2 && char.IsAsciiDigit(normalized[0]) ? normalized : null;
    }

    private async Task<MatterSearchResult> ByTaxIdAsync(
        string taxId, Guid? clientId, int limit, IReadOnlyList<IReadOnlyCollection<Guid>> boosts, bool fullTaxIds, CancellationToken ct)
    {
        var upper = SearchTerms.UpperBound(taxId);
        var persons = await db.Persons.AsNoTracking()
            .Where(p => string.Compare(p.TaxId, taxId) >= 0 && string.Compare(p.TaxId, upper) < 0 && p.TaxId!.StartsWith(taxId) && p.MergedIntoId == null
                && (fullTaxIds || p.Kind != PersonKind.Individual)) // no CPF match without persons.view-tax-ids (LGPD)
            .Select(p => p.Id).Take(TaxIdPersonCap).ToListAsync(ct);
        if (persons.Count == 0)
        {
            return MatterSearchResult.Empty;
        }

        var clients = await db.Clients.AsNoTracking().Where(c => persons.Contains(c.PersonId) && (clientId == null || c.Id == clientId))
            .Select(c => c.Id).Take(ClientCap).ToListAsync(ct);
        var matters = new Dictionary<Guid, Guid>();
        foreach (var chunk in clients.Chunk(InListChunk))
        {
            foreach (var m in await db.Matters.AsNoTracking().Where(m => chunk.Contains(m.ClientId)).Select(m => new { m.Id, m.ClientId }).Take(CandidateCap + 1).ToListAsync(ct))
            {
                matters[m.Id] = m.ClientId;
            }
        }

        var ranked = await RankAsync(matters.Keys, [], clientId, Math.Min(limit, WordResultCap), boosts, ct);
        return new MatterSearchResult(await HitsInOrderAsync(ranked, ct), matters.Count > CandidateCap, null, [], 0);
    }

    private sealed record WordCandidates(Dictionary<Guid, Guid> Matters, HashSet<Guid> Clients, bool Capped);

    private async Task<MatterSearchResult> ByWordsAsync(
        IReadOnlyList<string> words, Guid? clientId, int limit, IReadOnlyList<IReadOnlyCollection<Guid>> boosts, CancellationToken ct)
    {
        var candidates = new Dictionary<string, WordCandidates>(StringComparer.Ordinal);
        foreach (var word in words)
        {
            candidates[word] = await CandidatesAsync(word, clientId, ct);
        }

        // Drive from the word with the fewest candidates; check the others only against them.
        var driver = words.OrderBy(w => candidates[w].Capped ? 1 : 0).ThenBy(w => candidates[w].Matters.Count).First();
        var more = candidates[driver].Capped;
        var survivors = new Dictionary<Guid, Guid>(candidates[driver].Matters);
        foreach (var word in words.Where(w => w != driver))
        {
            survivors = await KeepMatchingAsync(survivors, word, candidates[word], ct);
        }

        // A boosted Matter (Recent, Favourite) beyond the caps is checked word by word, so it is never lost.
        if (more)
        {
            var boosted = new Dictionary<Guid, Guid>();
            var missing = boosts.SelectMany(b => b).Distinct().Where(id => !survivors.ContainsKey(id)).ToList();
            foreach (var chunk in missing.Chunk(InListChunk))
            {
                foreach (var m in await db.Matters.AsNoTracking().Where(m => chunk.Contains(m.Id)).Select(m => new { m.Id, m.ClientId }).ToListAsync(ct))
                {
                    boosted[m.Id] = m.ClientId;
                }
            }

            foreach (var word in words)
            {
                boosted = boosted.Count == 0 ? boosted : await KeepMatchingAsync(boosted, word, null, ct);
            }

            foreach (var (id, client) in boosted)
            {
                survivors[id] = client;
            }
        }

        var ranked = await RankAsync(survivors.Keys, words, clientId, limit, boosts, ct);
        var (clients, clientCount) = clientId is null ? await MatchingClientsAsync(words, candidates, ct) : ([], 0);
        return new MatterSearchResult(await HitsInOrderAsync(ranked, ct), more, null, clients, clientCount);
    }

    /// <summary>The Matters a word finds, capped: through its own terms, and through the terms of up to 200 Clients.</summary>
    private async Task<WordCandidates> CandidatesAsync(string word, Guid? clientId, CancellationToken ct)
    {
        var upper = SearchTerms.UpperBound(word);
        var direct = db.MatterSearchTerms.AsNoTracking().Where(t => string.Compare(t.Term, word) >= 0 && string.Compare(t.Term, upper) < 0);
        if (clientId is { } c)
        {
            direct = direct.Where(t => t.ClientId == c);
        }

        var rows = await direct.Select(t => new { t.MatterId, t.ClientId }).Take(RawTermCap + 1).ToListAsync(ct);
        var matters = new Dictionary<Guid, Guid>();
        foreach (var row in rows)
        {
            matters[row.MatterId] = row.ClientId;
        }

        var capped = rows.Count > RawTermCap || matters.Count > CandidateCap;

        var clientTerms = db.ClientSearchTerms.AsNoTracking().Where(t => string.Compare(t.Term, word) >= 0 && string.Compare(t.Term, upper) < 0);
        if (clientId is { } only)
        {
            clientTerms = clientTerms.Where(t => t.ClientId == only);
        }

        var clientRows = await clientTerms.Select(t => t.ClientId).Take(ClientCap * 2 + 1).ToListAsync(ct);
        var clients = clientRows.Distinct().Take(ClientCap + 1).ToHashSet();
        capped |= clientRows.Count > ClientCap * 2 || clients.Count > ClientCap;
        clients = clients.Take(ClientCap).ToHashSet();
        if (clients.Count > 0)
        {
            var ofClients = clients.ToList();
            var budget = CandidateCap + 1;
            foreach (var chunk in ofClients.Chunk(InListChunk))
            {
                var found = await db.Matters.AsNoTracking().Where(m => chunk.Contains(m.ClientId)).Select(m => new { m.Id, m.ClientId }).Take(budget).ToListAsync(ct);
                foreach (var m in found)
                {
                    matters[m.Id] = m.ClientId;
                }

                budget -= found.Count;
                if (budget <= 0)
                {
                    capped = true;
                    break;
                }
            }
        }

        capped |= matters.Count > CandidateCap;
        if (matters.Count > CandidateCap)
        {
            // Beyond the cap the set is incomplete anyway: rank only the first 2,000 (the picker asks for another word).
            matters = matters.Take(CandidateCap).ToDictionary(m => m.Key, m => m.Value);
        }

        return new WordCandidates(matters, clients, capped);
    }

    /// <summary>
    /// The Matters of <paramref name="from"/> that a word also finds. When the word's own candidates are complete, they are
    /// intersected in memory; otherwise the word is checked against these Matters' and their Clients' terms by id.
    /// </summary>
    private async Task<Dictionary<Guid, Guid>> KeepMatchingAsync(Dictionary<Guid, Guid> from, string word, WordCandidates? complete, CancellationToken ct)
    {
        if (complete is { Capped: false })
        {
            return from.Where(m => complete.Matters.ContainsKey(m.Key)).ToDictionary(m => m.Key, m => m.Value);
        }

        var upper = SearchTerms.UpperBound(word);
        var matched = new HashSet<Guid>();
        foreach (var chunk in from.Keys.Chunk(InListChunk))
        {
            matched.UnionWith(await db.MatterSearchTerms.AsNoTracking()
                .Where(t => chunk.Contains(t.MatterId) && string.Compare(t.Term, word) >= 0 && string.Compare(t.Term, upper) < 0)
                .Select(t => t.MatterId).ToListAsync(ct));
        }

        var clients = new HashSet<Guid>();
        foreach (var chunk in from.Values.Distinct().Chunk(InListChunk))
        {
            clients.UnionWith(await db.ClientSearchTerms.AsNoTracking()
                .Where(t => chunk.Contains(t.ClientId) && string.Compare(t.Term, word) >= 0 && string.Compare(t.Term, upper) < 0)
                .Select(t => t.ClientId).ToListAsync(ct));
        }

        return from.Where(m => matched.Contains(m.Key) || clients.Contains(m.Value)).ToDictionary(m => m.Key, m => m.Value);
    }

    /// <summary>Up to 5 Clients every word finds (by name), and how many (at most 200, the first word's cap).</summary>
    private async Task<(IReadOnlyList<ClientSummary> Clients, int Count)> MatchingClientsAsync(
        IReadOnlyList<string> words, Dictionary<string, WordCandidates> candidates, CancellationToken ct)
    {
        var clients = candidates[words[0]].Clients;
        foreach (var word in words.Skip(1))
        {
            if (clients.Count == 0)
            {
                break;
            }

            var upper = SearchTerms.UpperBound(word);
            var ids = clients.ToList();
            clients = (await db.ClientSearchTerms.AsNoTracking()
                .Where(t => ids.Contains(t.ClientId) && string.Compare(t.Term, word) >= 0 && string.Compare(t.Term, upper) < 0)
                .Select(t => t.ClientId).ToListAsync(ct)).ToHashSet();
        }

        if (clients.Count == 0)
        {
            return ([], 0);
        }

        var list = clients.ToList();
        var top = await db.Clients.AsNoTracking().Where(c => list.Contains(c.Id))
            .Select(c => new ClientSummary(c.Id, c.Code, c.Person.Name, c.PersonId)).ToListAsync(ct);
        return (top.OrderBy(c => c.Name, StringComparer.CurrentCulture).ThenBy(c => c.Code, StringComparer.Ordinal).Take(5).ToList(), clients.Count);
    }

    private static Dictionary<Guid, int> Tiers(IReadOnlyList<IReadOnlyCollection<Guid>> boosts)
    {
        var tiers = new Dictionary<Guid, int>();
        for (var i = 0; i < boosts.Count; i++)
        {
            foreach (var id in boosts[i])
            {
                tiers.TryAdd(id, i);
            }
        }

        return tiers;
    }

    private sealed record Light(Guid Id, Guid ClientId, string Number, string? TitleSearch, OpenStatus Status, DateOnly OpenedOn, bool Active);

    /// <summary>
    /// Ranks at most a few thousand candidates on a few columns read by primary key (spec, "Ranking"): Recent, Favourite,
    /// My Matters, open before closed, the title starting with the first word, every word in the title, newest opened, then
    /// the highest number. Inactive Matters are never listed.
    /// </summary>
    private async Task<List<Guid>> RankAsync(
        IEnumerable<Guid> ids, IReadOnlyList<string> words, Guid? clientId, int limit, IReadOnlyList<IReadOnlyCollection<Guid>> boosts, CancellationToken ct)
    {
        var rows = new List<Light>();
        foreach (var chunk in ids.Chunk(InListChunk))
        {
            rows.AddRange(await db.Matters.AsNoTracking().Where(m => chunk.Contains(m.Id) && m.Active)
                .Select(m => new Light(m.Id, m.ClientId, m.Number, m.TitleSearch, m.Status, m.OpenedOn, m.Active)).ToListAsync(ct));
        }

        var tiers = Tiers(boosts);
        bool TitleStarts(Light m) => words.Count > 0 && SearchTerms.Of(m.TitleSearch).FirstOrDefault()?.StartsWith(words[0], StringComparison.Ordinal) == true;
        bool AllInTitle(Light m)
        {
            var title = SearchTerms.Of(m.TitleSearch);
            return words.Count > 0 && words.All(w => title.Any(t => t.StartsWith(w, StringComparison.Ordinal)));
        }

        return rows.Where(m => clientId is null || m.ClientId == clientId)
            .OrderBy(m => tiers.GetValueOrDefault(m.Id, int.MaxValue))
            .ThenBy(m => m.Status == OpenStatus.Open ? 0 : 1)
            .ThenBy(m => TitleStarts(m) ? 0 : 1)
            .ThenBy(m => AllInTitle(m) ? 0 : 1)
            .ThenByDescending(m => m.OpenedOn)
            .ThenByDescending(m => m.Number.Length).ThenByDescending(m => m.Number, StringComparer.Ordinal)
            .Take(limit).Select(m => m.Id).ToList();
    }

    private async Task<IReadOnlyList<MatterSearchHit>> HitsInOrderAsync(List<Guid> ids, CancellationToken ct)
    {
        var hits = (await HitsAsync(ids, ct)).ToDictionary(h => h.Matter.Id);
        return ids.Where(hits.ContainsKey).Select(id => hits[id]).ToList();
    }

    /// <summary>
    /// "Meus casos" (ADR-0051): active Matters where the Professional is Responsible Partner, Reviewer, Requesting or
    /// Originating Professional, newest opened first; one indexed read per role, each capped at <paramref name="limit"/>.
    /// </summary>
    public async Task<IReadOnlyList<Guid>> OfProfessionalAsync(Guid professionalId, int limit, CancellationToken ct)
    {
        var found = new List<(Guid Id, DateOnly OpenedOn)>();
        async Task AddAsync(IQueryable<Matter> query) =>
            found.AddRange((await query.Where(m => m.Active).OrderByDescending(m => m.OpenedOn).Take(limit)
                .Select(m => new { m.Id, m.OpenedOn }).ToListAsync(ct)).Select(m => (m.Id, m.OpenedOn)));
        var matters = db.Matters.AsNoTracking();
        await AddAsync(matters.Where(m => m.ResponsiblePartnerId == professionalId));
        await AddAsync(matters.Where(m => m.ReviewerProfessionalId == professionalId));
        await AddAsync(matters.Where(m => m.RequestingProfessionalId == professionalId));
        await AddAsync(matters.Where(m => m.OriginatingProfessionalId == professionalId));
        return found.DistinctBy(m => m.Id).OrderByDescending(m => m.OpenedOn).Take(limit).Select(m => m.Id).ToList();
    }

    async Task<IReadOnlyList<MatterSearchHit>> IMatterSearch.HitsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) => await HitsAsync(ids, ct);

    private async Task<List<MatterSearchHit>> HitsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var hits = new List<MatterSearchHit>();
        foreach (var chunk in ids.Chunk(InListChunk))
        {
            hits.AddRange(await HitQuery(db.Matters.AsNoTracking().Where(m => chunk.Contains(m.Id))).ToListAsync(ct));
        }

        return hits;
    }

    private static IQueryable<MatterSearchHit> HitQuery(IQueryable<Matter> matters) => matters.Select(m => new MatterSearchHit(
        new MatterSummary(m.Id, m.Number, m.Title, m.ClientId, m.Client.Code, m.Client.Person.Name, m.Status == OpenStatus.Closed, m.ClosedOn, m.TimeEntriesBlocked, m.Active, m.OpenedOn, m.Code),
        false, m.OpenedOn));
}

/// <summary>
/// The Matters list filtered by its search box. <paramref name="Partial"/>: every word was too common to read whole (a surname),
/// so the list holds the matches among a bounded set of Matters, not all of them. <paramref name="Broad"/>: some word was that
/// common (an export then counts and writes in the worker).
/// </summary>
internal sealed record MatterListFilter(IQueryable<Matter> Query, bool Partial, bool Broad);
