using System.Globalization;
using System.Text.RegularExpressions;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Modules.Legal.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Legal.Application;

/// <summary>
/// The next Matter number and Client code (ADR-0049, docs/specs/matter-numbering.md, "Behaviour"): counter + 1 in the
/// scope, never the lowest gap; a number already taken (typed, or migrated above the counter) is skipped; a typed number must
/// be free and raises the counter when it is above it. Called inside the record's transaction, so the counter row stays locked
/// until the record is saved (two Users saving at once wait for each other instead of getting the same number). A typed number
/// locks the same row before it is checked, so a typed and an automatic number can't take the same value at once. After the
/// scope changes (per Client ⇄ firm-wide) the new scope's counter may be behind its numbers: the first taken number moves it
/// past the scope's highest, so it never walks through taken numbers one by one.
/// </summary>
internal sealed partial class MatterNumbering(LegalDbContext db)
{
    /// <summary>Taken numbers met at most before giving up; each one moves the counter past the scope's highest number.</summary>
    private const int MaxSkips = 20;

    [GeneratedRegex("^[A-Za-z0-9-]{1,20}$", RegexOptions.CultureInvariant)]
    private static partial Regex TypedCode();

    /// <summary>The number for a new Matter of <paramref name="client"/>, or the problem with the typed one.</summary>
    public async Task<(string? Number, FieldProblem? Problem)> MatterNumberAsync(Client client, string? typed, NumberingPolicy policy, CancellationToken ct)
    {
        var key = policy.CounterKey(client.Id);
        if (!string.IsNullOrWhiteSpace(typed))
        {
            var number = typed.Trim();
            if (!policy.ManualAllowed)
            {
                return (null, new("number", "manual-numbers-off", "This firm numbers Matters automatically; leave the number empty."));
            }

            if (!TypedCode().IsMatch(number))
            {
                return (null, new("number", "number-invalid", "Use 1 to 20 letters, digits or hyphens."));
            }

            // Lock the scope's counter first, then check: an automatic number being given at the same time waits.
            await db.SetCounterAtLeastAsync(key, 0, ct);
            await AlignAsync(client.Id, policy, ct);
            if (await HolderOfNumberAsync(client.Id, number, policy, ct) is { } holder)
            {
                return (null, new("number", "number-taken", $"Matter {holder.Code} – {holder.Title} already has this number."));
            }

            var code = policy.Format.Format(client.Code, number);
            if (await HolderOfCodeAsync(MatterCodeFormat.Key(code), ct) is { } other)
            {
                return (null, new("number", "code-taken", $"Matter {other.Code} – {other.Title} already has the code {code}."));
            }

            if (number.All(char.IsAsciiDigit) && number.Length <= 18)
            {
                await db.SetCounterAtLeastAsync(key, long.Parse(number, CultureInfo.InvariantCulture), ct);
            }

            return (number, null);
        }

        // Locks always in the same order, counter then scope marker, as the typed path takes them (no deadlock).
        await db.SetCounterAtLeastAsync(key, 0, ct);
        await AlignAsync(client.Id, policy, ct);
        for (var i = 0; i < MaxSkips; i++)
        {
            var number = (await db.NextAsync(key, ct)).ToString(CultureInfo.InvariantCulture);
            if (await HolderOfNumberAsync(client.Id, number, policy, ct) is not null)
            {
                // The counter is behind this scope's numbers (a scope change, or numbers typed or migrated above it).
                await db.SetCounterAtLeastAsync(key, await HighestNumberAsync(client.Id, policy, ct), ct);
                continue;
            }

            if (await HolderOfCodeAsync(MatterCodeFormat.Key(policy.Format.Format(client.Code, number)), ct) is null)
            {
                return (number, null);
            }

            // The code is another Client's (client codes differing only in case or separators, e.g. "ab" and "AB"): continue
            // after the highest number written under this code prefix, whichever Client holds it.
            await db.SetCounterAtLeastAsync(key, await HighestUnderPrefixAsync(client, policy, ct), ct);
        }

        return (null, new("number", "numbers-exhausted", "The next numbers are all taken; type a free number or ask the Tenant Admin."));
    }

    /// <summary>The code for a new Client: the next of the Tenant-wide counter, or the typed one when allowed and free.</summary>
    public async Task<(string? Code, FieldProblem? Problem)> ClientCodeAsync(string? typed, NumberingPolicy policy, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(typed))
        {
            // Upper case, as codes are compared and searched (SISJURI's are numbers; LegalDesk 12 matches CODIGO exactly).
            var code = typed.Trim().ToUpperInvariant();
            if (!policy.ManualAllowed)
            {
                return (null, new("code", "manual-numbers-off", "This firm numbers Clients automatically; leave the code empty."));
            }

            if (!TypedCode().IsMatch(code))
            {
                return (null, new("code", "code-invalid", "Use 1 to 20 letters, digits or hyphens."));
            }

            await db.SetCounterAtLeastAsync("client", 0, ct); // lock the Client counter before checking, as for Matters
            // Whatever the case of a migrated code ("ab" and "AB" would read the same): a read of client codes, typed codes only.
            if (await db.Clients.AsNoTracking().AnyAsync(c => c.Code.ToUpper() == code, ct))
            {
                return (null, new("code", "client-code-taken", "Another Client already has this code."));
            }

            if (code.All(char.IsAsciiDigit) && code.Length <= 18)
            {
                await db.SetCounterAtLeastAsync("client", long.Parse(code, CultureInfo.InvariantCulture), ct);
            }

            return (code, null);
        }

        for (var i = 0; i < MaxSkips; i++)
        {
            var code = (await db.NextAsync("client", ct)).ToString(CultureInfo.InvariantCulture);
            if (!await db.Clients.AsNoTracking().AnyAsync(c => c.Code == code, ct))
            {
                return (code, null);
            }

            // Taken (a code typed or migrated above the counter): continue after the highest numeric code.
            var codes = await db.Clients.AsNoTracking().Where(c => c.Code.Length <= 18).OrderByDescending(c => c.Code.Length)
                .ThenByDescending(c => c.Code).Select(c => c.Code).Take(50).ToListAsync(ct);
            await db.SetCounterAtLeastAsync("client", codes.Select(MatterCodeFormat.Leading).DefaultIfEmpty(0).Max(), ct);
        }

        return (null, new("code", "numbers-exhausted", "The next codes are all taken; type a free code."));
    }

    /// <summary>
    /// The scope marker: none or 0 while the firm has only ever numbered per Client (each Client's counter is then always
    /// right, nothing to check); 1 while firm-wide numbering is aligned; 2 per Client again after a firm-wide period.
    /// </summary>
    private const string ScopeMarker = "matter-scope";

    /// <summary>
    /// Makes the scope's counter at least its highest number after a scope change (ADR-0049 §2). Firm-wide: once per switch,
    /// the firm's highest number (one sorted read). Per Client after a firm-wide period: the Client's highest number (its own
    /// Matters). A firm that never numbered firm-wide pays one read of the marker.
    /// </summary>
    private async Task AlignAsync(Guid clientId, NumberingPolicy policy, CancellationToken ct)
    {
        if (!policy.TenantWide)
        {
            var marker = await db.CounterAsync(ScopeMarker, ct);
            if (marker is null or 0)
            {
                return;
            }

            await db.SetCounterAtLeastAsync(policy.CounterKey(clientId), await HighestNumberAsync(clientId, policy, ct), ct);
            if (marker == 1)
            {
                await db.SetCounterAsync(ScopeMarker, 2, ct);
            }

            return;
        }

        await db.SetCounterAtLeastAsync(ScopeMarker, 0, ct); // lock the marker: one switch is aligned once
        if (await db.CounterAsync(ScopeMarker, ct) != 1)
        {
            await db.SetCounterAtLeastAsync(policy.CounterKey(clientId), await HighestNumberAsync(clientId, policy, ct), ct);
            await db.SetCounterAsync(ScopeMarker, 1, ct);
        }
    }

    /// <summary>
    /// The highest numeric number in the scope: the longest numbers' greatest, as text ("104233" &gt; "99"): a Client's Matters,
    /// or, for the whole firm, one sorted read done once after a switch or when a generated number was taken.
    /// </summary>
    private async Task<long> HighestNumberAsync(Guid clientId, NumberingPolicy policy, CancellationToken ct)
    {
        var scope = policy.TenantWide ? db.Matters.AsNoTracking() : db.Matters.AsNoTracking().Where(m => m.ClientId == clientId);
        var numbers = await scope.Where(m => m.Number.Length <= 18).OrderByDescending(m => m.Number.Length).ThenByDescending(m => m.Number)
            .Select(m => m.Number).Take(50).ToListAsync(ct);
        return numbers.Select(MatterCodeFormat.Leading).DefaultIfEmpty(0).Max();
    }

    /// <summary>
    /// The highest number written under this Client's code prefix (the code with an empty number, e.g. "AB/"), from the code
    /// keys: a range scan of the unique code_key index, whichever Client holds them. 0 when the format puts nothing before the
    /// number.
    /// </summary>
    private async Task<long> HighestUnderPrefixAsync(Client client, NumberingPolicy policy, CancellationToken ct)
    {
        var sample = MatterCodeFormat.Key(policy.Format.Format(client.Code, "0"));
        var prefix = sample.TrimEnd('0');
        if (!prefix.EndsWith('/'))
        {
            return 0;
        }

        var upper = SearchTerms.UpperBound(prefix);
        var keys = await db.Matters.AsNoTracking()
            .Where(m => string.Compare(m.CodeKey, prefix) >= 0 && string.Compare(m.CodeKey, upper) < 0 && m.CodeKey.Length <= prefix.Length + 18)
            .OrderByDescending(m => m.CodeKey.Length).ThenByDescending(m => m.CodeKey).Select(m => m.CodeKey).Take(50).ToListAsync(ct);
        return keys.Select(k => MatterCodeFormat.Leading(k[prefix.Length..])).DefaultIfEmpty(0).Max();
    }

    private sealed record Holder(string Code, string Title);

    private Task<Holder?> HolderOfNumberAsync(Guid clientId, string number, NumberingPolicy policy, CancellationToken ct) =>
        (policy.TenantWide
            ? db.Matters.AsNoTracking().Where(m => m.Number == number)
            : db.Matters.AsNoTracking().Where(m => m.ClientId == clientId && m.Number == number))
        .Select(m => new Holder(m.Code, m.Title)).FirstOrDefaultAsync(ct);

    private Task<Holder?> HolderOfCodeAsync(string key, CancellationToken ct) =>
        db.Matters.AsNoTracking().Where(m => m.CodeKey == key).Select(m => new Holder(m.Code, m.Title)).FirstOrDefaultAsync(ct);
}
