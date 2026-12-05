namespace LegalDesk.Architecture.Tests;

/// <summary>
/// A Pre-bill line keeps a read-only mirror of its Time Entry's facts for the entries' filter (docs/specs/prebill-review-ux-v2.md §11
/// "The Time Entry's facts", step 8b2a): who worked, Activity Type, Productive Time, approval and Billing Review. It stays true because
/// an entry on a Pre-bill changes only through Billing's review acts, which refresh the line in the same transaction. These rules are
/// tripwires over the source, so a new writer is seen in review:
/// <list type="bullet">
/// <item>the domain's edits refuse a locked entry unless the call says it comes through the Pre-bill (<c>viaPrebill: true</c> or a Time
/// Entry's <c>…OnPrebill</c> method), and only <c>PrebillEntryEdits</c> (the review edits Billing calls) may say so;</item>
/// <item>a set-based update of those facts bypasses the domain, so only <c>PrebillItems</c> (the section's Billing Review, which Billing
/// mirrors in the same transaction) may write one;</item>
/// <item>the domain's approval acts (<c>Approve</c>, <c>Reject</c>, <c>Undo</c>) don't check the lock themselves: only
/// <c>TimeApprovalService</c> may call them, and it refuses a pre-billed entry (<c>entry-locked</c>), so no approval callback is needed;</item>
/// <item>the Pre-load rewrites an entry from its legacy row (<c>ApplyLegacy</c>, <c>ApplyLegacyApproval</c>, approval and
/// <c>OnPreBill</c> included): only <c>TimeEntriesPreload</c> may, and it must leave an entry on a platform Pre-bill or billed alone
/// (the spec's "Who else can change these facts").</item>
/// </list>
/// A new path that changes these facts on a pre-billed entry must refresh the line in its transaction and be added here.
/// </summary>
public sealed class PrebillLineMirrorBoundaryTests
{
    private static readonly string[] ViaPrebill = ["viaPrebill: true", ".SetDayOnPrebill(", ".SetActivityTypeOnPrebill("];

    private static readonly string[] BulkFactUpdates =
    [
        "SetProperty(e => e.BillingReviewStatus", "SetProperty(e => e.ApprovalStatus", "SetProperty(e => e.ActivityTypeId",
        "SetProperty(e => e.ProductiveMinutesSet", "SetProperty(e => e.ProfessionalId",
    ];

    [Fact]
    public void Only_the_Pre_bill_review_edits_change_a_pre_billed_entry()
    {
        var root = RepositoryRoot();
        var allowed = new[]
        {
            Path.Combine(root, "src", "Modules", "TimeExpense", "Application", "PrebillEntryEdits.cs"),
            Path.Combine(root, "src", "Modules", "TimeExpense", "Domain", "TimeEntry.cs"),
        };
        Assert.Empty(Offenders(root, ViaPrebill, allowed));
    }

    [Fact]
    public void Only_Time_Approval_and_the_Pre_load_change_an_entry_s_approval()
    {
        var root = RepositoryRoot();
        var timeExpense = Path.Combine(root, "src", "Modules", "TimeExpense");
        Assert.Empty(Offenders(root, ["entry.Approve(", "entry.Reject(", "entry.Undo()"], [Path.Combine(timeExpense, "Application", "TimeApprovalService.cs")]));
        Assert.Empty(Offenders(root, ["ApplyLegacyApproval("],
            [Path.Combine(timeExpense, "Preload", "TimeEntriesPreload.cs"), Path.Combine(timeExpense, "Domain", "TimeEntry.cs")]));
    }

    [Fact]
    public void Only_the_section_s_Billing_Review_updates_entry_facts_in_bulk()
    {
        var root = RepositoryRoot();
        var allowed = new[] { Path.Combine(root, "src", "Modules", "TimeExpense", "Application", "PrebillItems.cs") };
        Assert.Empty(Offenders(root, BulkFactUpdates, allowed));
    }

    private static IEnumerable<string> Offenders(string root, string[] tokens, string[] allowed) =>
        from file in Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
        where !allowed.Contains(file)
            && !file.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
            && !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
        let text = File.ReadAllText(file)
        from token in tokens
        where text.Contains(token, StringComparison.Ordinal)
        select $"{Path.GetRelativePath(root, file)}: {token}";

    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "LegalDesk.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("LegalDesk.sln not found above the test output folder.");
    }
}
