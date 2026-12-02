using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Contracts;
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
    public void Coverage_changes_list_only_rows_that_differ_and_fit_the_column_whole()
    {
        var before = new List<CoverageLine> { new("63/1", ItemKind.Fees, new(2026, 1, 1), null, null), new("63/1", ItemKind.Expenses, new(2026, 1, 1), null, null) };
        var after = new List<CoverageLine> { new("63/1", ItemKind.Fees, new(2026, 1, 1), null, 10m), new("63/1", ItemKind.Expenses, new(2026, 1, 1), null, null) };
        var item = Assert.Single(HistoryDetail.CoverageDiff(before, after));
        Assert.Equal(("Fees", "10.00"), ((string)item["kind"]!, (string)item["after"]!["discount"]!));

        var many = Enumerable.Range(0, 200).Select(i => HistoryDetail.Field("notes", new string('x', 250), $"v{i}")).ToList();
        var text = HistoryDetail.Serialize(many, 4000)!;
        Assert.True(text.Length <= 4000);
        Assert.True((int)JsonNode.Parse(text)!["more"]! > 0);
    }

    [Fact]
    public void Five_thousand_coverage_lines_fit_the_column_whole_in_linear_time()
    {
        var items = Enumerable.Range(0, 5_000)
            .Select(i => HistoryDetail.Coverage($"{1000 + i}/1", ItemKind.Fees, null, new CoverageSpan(new DateOnly(2026, 12, 1), null))).ToList();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var text = HistoryDetail.Serialize(items, 4000)!;
        watch.Stop();
        Assert.True(text.Length <= 4000, $"{text.Length} characters");
        var root = JsonNode.Parse(text)!;
        Assert.Equal(5_000, root["items"]!.AsArray().Count + (int)root["more"]!);
        Assert.True(watch.ElapsedMilliseconds < 1_000, $"{watch.ElapsedMilliseconds} ms");
        Assert.Equal("{\"v\":1,\"items\":[{\"field\":\"name\",\"before\":\"a\",\"after\":\"b\"}]}",
            HistoryDetail.Serialize([HistoryDetail.Field("name", "a", "b")], 4000)); // the same JSON as before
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
