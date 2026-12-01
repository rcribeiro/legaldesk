using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Structured history rows always fit their column whole (never cut mid-JSON) and never split a character.</summary>
public sealed class HistoryDetailTests
{
    [Fact]
    public void A_long_value_is_cut_without_splitting_a_surrogate_pair()
    {
        var cut = HistoryDetail.Cut(new string('a', 298) + "😀" + new string('b', 50));
        Assert.EndsWith("a…", cut, StringComparison.Ordinal);
        Assert.False(char.IsHighSurrogate(cut[^2]));
    }

    [Fact]
    public void A_Work_Group_change_with_hundreds_of_members_fits_its_column_as_valid_JSON()
    {
        var today = new DateOnly(2026, 12, 1);
        var ids = Enumerable.Range(0, 600).Select(_ => Guid.NewGuid()).ToList();
        var initials = ids.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => $"PROFISSIONAL{x.i:000}");
        var changes = ids.Select((id, i) => new MembershipChange(id, i < 300 ? MembershipChangeKind.Added : MembershipChangeKind.Removed,
            WorkGroupRole.Member, null, today.AddDays(-i), null, null)).ToList();
        var text = WorkGroupHistory.Serialize(listed => [WorkGroupHistory.Members(changes, initials, today, new HashSet<Guid>(), listed)])!;
        Assert.True(text.Length <= WorkGroupChange.ChangeMaxLength, $"{text.Length} characters");
        var members = JsonNode.Parse(text)!["items"]![0]!;
        Assert.Equal("members", (string)members["t"]!);
        Assert.True((int)members["more"]! > 0);
    }
}
