using System.Security.Cryptography;
using System.Text;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>A request seen before: replay its answer, or refuse a key reused with another body (422 <c>idempotency-key-reused</c>).</summary>
public abstract record ReviewRequestSeen;

public sealed record ReviewRequestReplay(int Status, string Outcome) : ReviewRequestSeen;

public sealed record ReviewRequestKeyReused : ReviewRequestSeen
{
    public const string Code = "idempotency-key-reused";
}

/// <summary>
/// The review's idempotency (docs/specs/prebill-review.md §3.8.3): every write carries <c>Idempotency-Key</c> (a UUID per user action);
/// <c>prebill_review_request (prebill_id, key)</c> is unique and keeps the answer, so a retry answers the same without acting twice. The
/// act checks first (§3.8.2 step 1) and records its answer in its own transaction (step 7); two retries racing each other meet at the
/// unique key, and the loser's transaction rolls back. Rows older than 7 days are purged by the nightly layer check.
/// </summary>
internal sealed class PrebillReviewRequests(BillingDbContext db, BillingClock clock)
{
    /// <summary>SHA-256 (hex) of the body as sent.</summary>
    public static string Hash(string body) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(body)));

    /// <summary>Null when the key is new for this Pre-bill.</summary>
    public async Task<ReviewRequestSeen?> SeenAsync(Guid prebillId, string key, string bodyHash, CancellationToken ct)
    {
        var seen = await db.PrebillReviewRequests.AsNoTracking().Where(r => r.PrebillId == prebillId && r.IdempotencyKey == key)
            .Select(r => new { r.BodyHash, r.Status, r.Outcome }).FirstOrDefaultAsync(ct);
        return seen is null ? null
            : seen.BodyHash != bodyHash ? new ReviewRequestKeyReused()
            : new ReviewRequestReplay(seen.Status, seen.Outcome);
    }

    /// <summary>Keeps the answer, in the act's transaction (saved with it).</summary>
    public void Record(Guid prebillId, string key, string bodyHash, int status, string outcome)
    {
        if (key.Length is 0 or > PrebillReviewRequest.KeyMaxLength)
        {
            throw new ArgumentException($"An Idempotency-Key has 1 to {PrebillReviewRequest.KeyMaxLength} characters.", nameof(key));
        }

        db.PrebillReviewRequests.Add(PrebillReviewRequest.Record(prebillId, key, bodyHash, status, outcome, clock.Now));
    }

    /// <summary>Whether a save failed because a concurrent retry recorded the same key first (then answer as <see cref="SeenAsync"/> says).</summary>
    public static bool IsDuplicate(DbUpdateException e) => DbErrors.IsUniqueViolation(e);
}
