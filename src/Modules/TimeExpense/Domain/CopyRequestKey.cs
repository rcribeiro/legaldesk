using System.Security.Cryptography;
using System.Text;

namespace LegalDesk.Modules.TimeExpense.Domain;

/// <summary>
/// One copy a batch request already saved (docs/specs/timesheet-productivity.md §3.2, §3.4): the client's <c>Idempotency-Key</c>,
/// the User and the copy's own part (its day, or its Matter), hashed, with the entry it created. A network retry with the same key
/// answers that entry instead of copying again; the other rows are tried again. Saved in the entry's own transaction, so a crash
/// mid-batch leaves exactly the copies that exist. Kept a day (<see cref="Lifetime"/>), then purged.
/// </summary>
public sealed class CopyRequestKey(string key, Guid entryId, DateTimeOffset createdAt)
{
    /// <summary>How long a key answers a retry.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(1);

    /// <summary>The client's key is at most this long.</summary>
    public const int MaxClientKeyLength = 100;

    /// <summary>SHA-256 of user, client key and the copy's part, in hex: a fixed width whatever the login and key.</summary>
    public string Key { get; private set; } = key;

    /// <summary>The entry the copy created. No foreign key: deleting the entry later doesn't need to touch this row.</summary>
    public Guid EntryId { get; private set; } = entryId;

    public DateTimeOffset CreatedAt { get; private set; } = createdAt;

    public static string Of(string user, string clientKey, string part) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{user}\n{clientKey}\n{part}")));
}
