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
/// until the record is saved (two Users saving at once wait for each other instead of getting the same number).
/// </summary>
internal sealed partial class MatterNumbering(LegalDbContext db)
{
    /// <summary>Taken numbers skipped at most, before giving up (a counter far below a block of reserved numbers).</summary>
    private const int MaxSkips = 1_000;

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

        for (var i = 0; i < MaxSkips; i++)
        {
            var number = (await db.NextAsync(key, ct)).ToString(CultureInfo.InvariantCulture);
            if (await HolderOfNumberAsync(client.Id, number, policy, ct) is null
                && await HolderOfCodeAsync(MatterCodeFormat.Key(policy.Format.Format(client.Code, number)), ct) is null)
            {
                return (number, null);
            }
        }

        return (null, new("number", "numbers-exhausted", "The next numbers are all taken; type a free number or ask the Tenant Admin."));
    }

    /// <summary>The code for a new Client: the next of the Tenant-wide counter, or the typed one when allowed and free.</summary>
    public async Task<(string? Code, FieldProblem? Problem)> ClientCodeAsync(string? typed, NumberingPolicy policy, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(typed))
        {
            var code = typed.Trim();
            if (!policy.ManualAllowed)
            {
                return (null, new("code", "manual-numbers-off", "This firm numbers Clients automatically; leave the code empty."));
            }

            if (!TypedCode().IsMatch(code))
            {
                return (null, new("code", "code-invalid", "Use 1 to 20 letters, digits or hyphens."));
            }

            if (await db.Clients.AsNoTracking().AnyAsync(c => c.Code == code, ct))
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
        }

        return (null, new("code", "numbers-exhausted", "The next codes are all taken; type a free code."));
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
