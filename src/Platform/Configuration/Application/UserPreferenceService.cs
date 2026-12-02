using System.Text.RegularExpressions;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Configuration.Domain;
using LegalDesk.Platform.Configuration.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Configuration.Application;

/// <summary>Reads and writes the signed-in User's own <see cref="UserPreference"/>s.</summary>
public sealed partial class UserPreferenceService(ConfigurationDbContext db, TimeProvider clock) : IUserPreferences
{
    public const int MaxNameLength = 100;
    public const int MaxValueLength = 2000;

    /// <summary>Enough for every Guided Tour and screen setting; stops a buggy or hostile client filling the table.</summary>
    public const int MaxPerUser = 200;

    /// <summary>Lower-case letters, digits, dots, dashes and underscores, starting with a letter or digit.</summary>
    public static bool IsValidName(string name) => name.Length <= MaxNameLength && NamePattern().IsMatch(name);

    public Task<string?> GetAsync(string login, string name, CancellationToken cancellationToken) =>
        db.UserPreferences.AsNoTracking().Where(p => p.UserName == login && p.Name == name).Select(p => p.Value).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<(string Login, string Name), string>> GetManyAsync(
        IReadOnlyCollection<string> logins, IReadOnlyCollection<string> names, CancellationToken cancellationToken)
    {
        var result = new Dictionary<(string, string), string>();
        // IN lists of 500 (Oracle's limit is 1,000), a few names each: one indexed read per chunk.
        foreach (var chunk in logins.Distinct(StringComparer.Ordinal).Chunk(500))
        {
            var rows = await db.UserPreferences.AsNoTracking().Where(p => chunk.Contains(p.UserName) && names.Contains(p.Name))
                .Select(p => new { p.UserName, p.Name, p.Value }).ToListAsync(cancellationToken);
            foreach (var row in rows)
            {
                result[(row.UserName, row.Name)] = row.Value;
            }
        }

        return result;
    }

    public async Task<IReadOnlyDictionary<string, string>> ListAsync(string userName, CancellationToken ct) =>
        await db.UserPreferences.AsNoTracking()
            .Where(p => p.UserName == userName)
            .ToDictionaryAsync(p => p.Name, p => p.Value, StringComparer.Ordinal, ct);

    /// <summary>Saves a preference; false when it is new and the User already has <see cref="MaxPerUser"/>.</summary>
    public async Task<bool> SetAsync(string userName, string name, string value, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var existing = await db.UserPreferences.FirstOrDefaultAsync(p => p.UserName == userName && p.Name == name, ct);
        if (existing is null && await db.UserPreferences.CountAsync(p => p.UserName == userName, ct) >= MaxPerUser)
        {
            return false;
        }

        if (existing is null)
        {
            db.UserPreferences.Add(new UserPreference(userName, name, value, now));
        }
        else
        {
            existing.Change(value, now);
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException) when (existing is null)
        {
            // The same User saved the same preference from another tab at the same moment: the last write wins.
            db.ChangeTracker.Clear();
            var row = await db.UserPreferences.FirstAsync(p => p.UserName == userName && p.Name == name, ct);
            row.Change(value, now);
            await db.SaveChangesAsync(ct);
        }

        return true;
    }

    public async Task RemoveAsync(string userName, string name, CancellationToken ct) =>
        await db.UserPreferences.Where(p => p.UserName == userName && p.Name == name).ExecuteDeleteAsync(ct);

    [GeneratedRegex("^[a-z0-9][a-z0-9._-]*$")]
    private static partial Regex NamePattern();
}
