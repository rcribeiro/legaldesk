using LegalDesk.Modules.Legal.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace LegalDesk.Modules.Legal.Infrastructure;

/// <summary>
/// Keeps <c>matter_search_term</c> and <c>client_search_term</c> in step with the records they describe, inside the same
/// <c>SaveChanges</c> (docs/specs/matter-search.md, "Maintenance"; ADR-0003: application code, never triggers). It runs for
/// every save of the Legal module, so the API, the Pre-load and Person merges all keep the terms right.
/// </summary>
internal static class SearchTermsMaintenance
{
    /// <summary>The terms a Matter is found by: the words of its title, and its number (and Matter Code) as codes.</summary>
    public static IEnumerable<(string Term, string Source)> TermsOf(Matter matter)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var term in SearchTerms.Of(matter.Title))
        {
            if (seen.Add(term))
            {
                yield return (term, MatterSearchTerm.Title);
            }
        }

        foreach (var code in CodesOf(matter))
        {
            if (SearchTerms.OfCode(code) is { } term && seen.Add(term))
            {
                yield return (term, MatterSearchTerm.Code);
            }
        }
    }

    /// <summary>The terms a Client is found by: its Person's name and trade name words, and its code.</summary>
    public static IEnumerable<string> TermsOf(Client client, Person person) =>
        SearchTerms.Of(person.Name).Concat(SearchTerms.Of(person.TradeName))
            .Concat(SearchTerms.OfCode(client.Code) is { } code ? [code] : [])
            .Distinct(StringComparer.Ordinal);

    private static IEnumerable<string?> CodesOf(Matter matter)
    {
        yield return matter.Number;
        yield return matter.Code;
    }

    public static async Task SyncAsync(LegalDbContext db, CancellationToken ct)
    {
        var tracker = db.ChangeTracker;
        tracker.DetectChanges();

        var matters = tracker.Entries<Matter>()
            .Where(e => e.State == EntityState.Added || (e.State == EntityState.Modified && Changed(e, nameof(Matter.Title), nameof(Matter.Number), nameof(Matter.Code))))
            .Select(e => e.Entity).ToList();
        var clients = tracker.Entries<Client>()
            .Where(e => e.State == EntityState.Added || (e.State == EntityState.Modified && Changed(e, nameof(Client.Code), nameof(Client.PersonId))))
            .Select(e => e.Entity).ToList();
        var renamed = tracker.Entries<Person>()
            .Where(e => e.State == EntityState.Modified && Changed(e, nameof(Person.Name), nameof(Person.TradeName)))
            .Select(e => e.Entity.Id).ToList();

        if (matters.Count > 0)
        {
            await SyncMattersAsync(db, matters, ct);
        }

        // A renamed Person rewrites its Clients' terms (a few rows), never their Matters'.
        if (renamed.Count > 0)
        {
            var known = clients.Select(c => c.Id).ToHashSet();
            foreach (var chunk in renamed.Chunk(500)) // Oracle allows at most 1,000 values in an IN list
            {
                clients.AddRange((await db.Clients.Where(c => chunk.Contains(c.PersonId)).ToListAsync(ct)).Where(c => known.Add(c.Id)));
            }
        }

        if (clients.Count > 0)
        {
            await SyncClientsAsync(db, clients, tracker, ct);
        }
    }

    private static bool Changed(EntityEntry entry, params string[] properties) => properties.Any(p => entry.Property(p).IsModified);

    private static async Task SyncMattersAsync(LegalDbContext db, List<Matter> matters, CancellationToken ct)
    {
        var existing = new Dictionary<Guid, List<MatterSearchTerm>>();
        var modified = matters.Where(m => db.Entry(m).State == EntityState.Modified).Select(m => m.Id).ToList();
        foreach (var chunk in modified.Chunk(500))
        {
            foreach (var row in await db.MatterSearchTerms.Where(t => chunk.Contains(t.MatterId)).ToListAsync(ct))
            {
                (existing.TryGetValue(row.MatterId, out var list) ? list : existing[row.MatterId] = []).Add(row);
            }
        }

        foreach (var matter in matters)
        {
            var wanted = TermsOf(matter).ToDictionary(t => t.Term, t => t.Source, StringComparer.Ordinal);
            var rows = existing.GetValueOrDefault(matter.Id) ?? [];
            foreach (var row in rows)
            {
                if (!wanted.TryGetValue(row.Term, out var source))
                {
                    db.MatterSearchTerms.Remove(row);
                }
                else if (row.Source != source)
                {
                    row.SetSource(source);
                }
            }

            foreach (var (term, source) in wanted.Where(w => rows.All(r => r.Term != w.Key)))
            {
                db.MatterSearchTerms.Add(new MatterSearchTerm(matter.Id, term, matter.ClientId, source));
            }
        }
    }

    private static async Task SyncClientsAsync(LegalDbContext db, List<Client> clients, ChangeTracker tracker, CancellationToken ct)
    {
        var existing = new Dictionary<Guid, List<ClientSearchTerm>>();
        var modified = clients.Where(c => db.Entry(c).State != EntityState.Added).Select(c => c.Id).ToList();
        foreach (var chunk in modified.Chunk(500))
        {
            foreach (var row in await db.ClientSearchTerms.Where(t => chunk.Contains(t.ClientId)).ToListAsync(ct))
            {
                (existing.TryGetValue(row.ClientId, out var list) ? list : existing[row.ClientId] = []).Add(row);
            }
        }

        var personIds = clients.Select(c => c.PersonId).Distinct().ToList();
        var persons = tracker.Entries<Person>().Select(e => e.Entity).Where(p => personIds.Contains(p.Id)).ToDictionary(p => p.Id);
        foreach (var chunk in personIds.Where(id => !persons.ContainsKey(id)).Chunk(500))
        {
            foreach (var p in await db.Persons.AsSplitQuery().Where(p => chunk.Contains(p.Id)).ToListAsync(ct))
            {
                persons[p.Id] = p;
            }
        }

        foreach (var client in clients)
        {
            if (!persons.TryGetValue(client.PersonId, out var person))
            {
                continue;
            }

            var wanted = TermsOf(client, person).ToHashSet(StringComparer.Ordinal);
            var rows = existing.GetValueOrDefault(client.Id) ?? [];
            foreach (var row in rows.Where(r => !wanted.Contains(r.Term)))
            {
                db.ClientSearchTerms.Remove(row);
            }

            foreach (var term in wanted.Except(rows.Select(r => r.Term), StringComparer.Ordinal))
            {
                db.ClientSearchTerms.Add(new ClientSearchTerm(client.Id, term));
            }
        }
    }
}
