using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Domain;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The numbering rules of docs/specs/invoices.md §3.3: tests/conformance/invoice-series.json (which series an Invoice takes, gapless
/// allocation with reserved ranges and the ceiling), and a property test that allocation never repeats or skips a free number.
/// </summary>
public sealed class InvoiceSeriesConformanceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);
    private static readonly JsonNode File = JsonNode.Parse(System.IO.File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "conformance", "invoice-series.json")))!;

    public static TheoryData<string> ChooseCases() => [.. File["choose"]!.AsArray().Select(c => (string)c!["name"]!)];

    public static TheoryData<string> AllocateCases() => [.. File["allocate"]!.AsArray().Select(c => (string)c!["name"]!)];

    [Theory]
    [MemberData(nameof(ChooseCases))]
    public void Choose(string name)
    {
        var c = File["choose"]!.AsArray().Single(x => (string)x!["name"]! == name)!;
        var i = c["input"]!;
        var input = new SeriesChoiceInput(
            Enum.Parse<SeriesDocument>((string)i["document"]!), (string)i["currency"]!, (string)i["functionalCurrency"]!, (bool)i["fees"]!, (bool)i["expenses"]!,
            [.. i["kinds"]!.AsArray().Select(k => Enum.Parse<SeriesKind>((string)k!))]);
        var expected = (string?)c["expected"];
        Assert.Equal(expected, InvoiceSeries.Choose(input)?.ToString());
    }

    [Theory]
    [MemberData(nameof(AllocateCases))]
    public void Allocate(string name)
    {
        var c = File["allocate"]!.AsArray().Single(x => (string)x!["name"]! == name)!;
        var i = c["input"]!;
        var reserved = i["reserved"]!.AsArray().Select(r => new NumberRange((long)r![0]!, (long)r[1]!)).ToList();
        var count = (int)i["count"]!;
        var result = InvoiceSeries.Allocate((long)i["next"]!, count, (long?)i["last"], reserved);
        var e = c["expected"]!;
        if ((bool?)e["exhausted"] == true)
        {
            Assert.True(result.Exhausted(count));
        }
        else
        {
            Assert.False(result.Exhausted(count));
            Assert.Equal(e["numbers"]!.AsArray().Select(n => (long)n!), result.Numbers);
        }

        Assert.Equal((long)e["next"]!, result.Numbers.Count == count ? result.Next : (long)i["next"]!);
    }

    /// <summary>Many allocations in a row with random ranges: the numbers taken are exactly the free numbers, in order, none twice.</summary>
    [Fact]
    public void Successive_allocations_take_every_free_number_once()
    {
        var random = new Random(20261203);
        for (var run = 0; run < 200; run++)
        {
            var ranges = new List<NumberRange>();
            for (var r = 0; r < random.Next(0, 6); r++)
            {
                var from = random.Next(1, 300);
                ranges.Add(new(from, from + random.Next(0, 20)));
            }

            var next = (long)random.Next(1, 50);
            var start = InvoiceSeries.Skip(next, [.. ranges.OrderBy(x => x.From)]);
            var taken = new List<long>();
            while (taken.Count < 200)
            {
                var result = InvoiceSeries.Allocate(next, random.Next(0, 7), null, ranges);
                taken.AddRange(result.Numbers);
                next = result.Next;
            }

            var free = Enumerable.Range((int)start, 2000).Select(n => (long)n).Where(n => !ranges.Any(x => x.Contains(n))).Take(taken.Count);
            Assert.Equal(free, taken);
        }
    }

    /// <summary>
    /// A series takes numbers only when it can take them all (invoices.md §3.3): an exhausted take moves neither the counter nor the
    /// highest issued, so the numbers it could have given are still free and no gap opens; reserved ranges are skipped.
    /// </summary>
    [Fact]
    public void A_series_moves_its_counter_only_when_every_number_was_taken()
    {
        var series = InvoiceNumberingSeries.Create(Guid.NewGuid(), SeriesDocument.Invoice, SeriesKind.Standard, 1, 6, " NF ", "ana", Now);
        Assert.Equal(("NF", 1L, (long?)null), (series.Prefix, series.MinimumNext, series.HighestIssued));
        series.Reserve(2, 3, "  issued by hand ", "ana", Now);

        Assert.Empty(series.Take(0, "ana", Now).Numbers);
        Assert.Equal((1L, (long?)null), (series.NextNumber, series.HighestIssued));

        Assert.Equal([1L, 4L], series.Take(2, "ana", Now).Numbers);
        Assert.Equal((5L, (long?)4L, 5L), (series.NextNumber, series.HighestIssued, series.MinimumNext));

        var exhausted = series.Take(3, "ana", Now); // only 5 and 6 are left under the ceiling
        Assert.True(exhausted.Exhausted(3));
        Assert.Equal((5L, (long?)4L), (series.NextNumber, series.HighestIssued));

        Assert.Equal([5L, 6L], series.Take(2, "ana", Now).Numbers);
        Assert.Equal((7L, (long?)6L), (series.NextNumber, series.HighestIssued));
    }

    /// <summary>A draft series is always standard; the last issue date of a series never goes back (a higher number never has an earlier date).</summary>
    [Fact]
    public void A_draft_series_is_standard_and_the_last_issue_date_never_goes_back()
    {
        var draft = InvoiceNumberingSeries.Create(Guid.NewGuid(), SeriesDocument.Draft, SeriesKind.ForeignCurrency, 1, null, "   ", "ana", Now);
        Assert.Equal((SeriesKind.Standard, (string?)null), (draft.Kind, draft.Prefix));
        Assert.Equal(SeriesKind.ExpensesOnly, InvoiceNumberingSeries.Create(Guid.NewGuid(), SeriesDocument.Invoice, SeriesKind.ExpensesOnly, 1, null, null, "ana", Now).Kind);

        draft.Dated(new(2026, 12, 5));
        draft.Dated(new(2026, 12, 3));
        Assert.Equal(new DateOnly(2026, 12, 5), draft.LastIssueDate);
        draft.Dated(new(2026, 12, 7));
        Assert.Equal(new DateOnly(2026, 12, 7), draft.LastIssueDate);
    }

    /// <summary>The Pre-load moves the counter and the highest issued to the legacy's, never down (a re-run after platform documents, §6.3).</summary>
    [Fact]
    public void The_legacy_values_never_move_the_counter_down()
    {
        var series = InvoiceNumberingSeries.Create(Guid.NewGuid(), SeriesDocument.Invoice, SeriesKind.Standard, 1, null, null, "preload", Now);
        Assert.True(series.ApplyLegacy(1, null, 41, 42, "preload", Now));
        Assert.Equal((42L, (long?)41L, 42L), (series.NextNumber, series.HighestIssued, series.MinimumNext));

        series.Take(3, "ana", Now); // the platform issued 42 to 44
        Assert.False(series.ApplyLegacy(1, null, 41, 42, "preload", Now));
        Assert.Equal((45L, (long?)44L), (series.NextNumber, series.HighestIssued));

        Assert.True(series.ApplyLegacy(1, null, 50, 51, "preload", Now));
        Assert.Equal((51L, (long?)50L), (series.NextNumber, series.HighestIssued));

        Assert.True(series.ApplyLegacy(10, 900, null, 11, "preload", Now)); // a new band; nothing issued in it is lower
        Assert.Equal((10L, (long?)900L, 51L, (long?)50L), (series.FirstNumber, series.LastNumber, series.NextNumber, series.HighestIssued));
        Assert.False(series.ApplyLegacy(10, 900, 50, 51, "preload", Now)); // the same values change nothing

        // Each value alone is a change, and only a change records who made it.
        var later = Now.AddDays(1);
        Assert.False(series.ApplyLegacy(10, 900, null, 11, "rerun", later));
        Assert.Equal(("preload", Now), (series.UpdatedBy, series.UpdatedAt));
        Assert.True(series.ApplyLegacy(10, 950, null, 11, "rerun", later));
        Assert.Equal(("rerun", later), (series.UpdatedBy, series.UpdatedAt));
        Assert.True(series.ApplyLegacy(10, 950, 60, 11, "rerun", later));
        Assert.Equal((51L, (long?)60L), (series.NextNumber, series.HighestIssued));
        Assert.True(series.ApplyLegacy(20, 950, 60, 11, "rerun", later));
        Assert.Equal(20L, series.FirstNumber);
    }

    /// <summary>A reserved range keeps its reason trimmed; once unreserved, its numbers are free again.</summary>
    [Fact]
    public void An_unreserved_range_gives_its_numbers_back()
    {
        var series = InvoiceNumberingSeries.Create(Guid.NewGuid(), SeriesDocument.Invoice, SeriesKind.Standard, 1, null, null, "ana", Now);
        var range = series.Reserve(1, 2, "  issued by hand ", "ana", Now);
        Assert.Equal("issued by hand", range.Reason);
        Assert.Null(series.Reserve(5, 5, "   ", "ana", Now).Reason);
        series.Unreserve(range, "ana", Now);
        Assert.Equal([1L, 2L, 3L], series.Take(3, "ana", Now).Numbers);
        Assert.Throws<ArgumentOutOfRangeException>(() => InvoiceSeries.Allocate(1, -1, null, []));
    }

    /// <summary>A Tenant Admin's change lists what changed, for the series history; the same values change nothing.</summary>
    [Fact]
    public void A_change_lists_what_changed()
    {
        var series = InvoiceNumberingSeries.Create(Guid.NewGuid(), SeriesDocument.Invoice, SeriesKind.Standard, 1, null, "A", "ana", Now);
        var later = Now.AddHours(1);
        Assert.Empty(series.Change(1, null, " A ", true, "bruno", later));
        Assert.Equal(("ana", Now, false), (series.UpdatedBy, series.UpdatedAt, series.LastNumberSetByUser));

        Assert.Equal(["next 1 → 100", "last — → 999", "prefix A → —", "deactivated"], series.Change(100, 999, " ", false, "bruno", later));
        Assert.Equal((100L, (long?)999L, (string?)null, false, true), (series.NextNumber, series.LastNumber, series.Prefix, series.Active, series.LastNumberSetByUser));
        Assert.Equal(("bruno", later), (series.UpdatedBy, series.UpdatedAt));
        Assert.Equal(["last 999 → —", "prefix — → B", "activated"], series.Change(100, null, "B", true, "bruno", later));
    }

    /// <summary>One office's Invoice series must not overlap: a series starting at another's last number overlaps it; drafts and other offices don't count.</summary>
    [Fact]
    public void Overlapping_series_are_found_per_office_and_a_shared_boundary_number_overlaps()
    {
        Guid office = Guid.NewGuid(), other = Guid.NewGuid();
        InvoiceNumberingSeries Series(Guid at, SeriesKind kind, long first, long? last, SeriesDocument document = SeriesDocument.Invoice) =>
            InvoiceNumberingSeries.Create(at, document, kind, first, last, null, "ana", Now);

        var standard = Series(office, SeriesKind.Standard, 1, 100);
        var expenses = Series(office, SeriesKind.ExpensesOnly, 100, 200); // shares 100 with the standard series
        var foreign = Series(office, SeriesKind.ForeignCurrency, 201, null);
        var openEnded = Series(other, SeriesKind.Standard, 1, null);
        var later = Series(other, SeriesKind.ForeignCurrency, 9_000_000_000, null); // inside the open-ended series of the other office
        var draft = Series(office, SeriesKind.Standard, 1, null, SeriesDocument.Draft);
        var found = InvoiceNumberingSeries.Overlapping([foreign, expenses, standard, openEnded, later, draft]).ToList();
        Assert.Equal(2, found.Count);
        Assert.Contains((standard, expenses), found);
        Assert.Contains((openEnded, later), found);
        Assert.Empty(InvoiceNumberingSeries.Overlapping([Series(office, SeriesKind.Standard, 1, 99), Series(office, SeriesKind.ExpensesOnly, 100, null)]));
    }

    /// <summary>
    /// SISJURI's bands per office (§6.3; ATU:10562-10790): with foreign currency and expenses both apart the highest band stops below
    /// the foreign-currency expense band (NUMINIFATDESP + NUMINIFATINTER); a start of 0 (SISJURI's NVL default) is a band not used and
    /// gives no ceiling; a band that is on without a start above 1 is a Problem and only the standard series comes over.
    /// </summary>
    [Fact]
    public void Legacy_bands_stop_below_the_foreign_expense_band_and_a_start_of_0_is_a_band_not_used()
    {
        static List<(SeriesKind, long, long?)> Bands(params (string Name, string Value)[] preferences)
        {
            var map = preferences.ToDictionary(p => p.Name, p => ((string?)p.Value, new Dictionary<long, string>()), StringComparer.Ordinal);
            var report = new LegalDesk.Platform.Migration.Contracts.EntityReport();
            var bands = LegalDesk.Modules.Billing.Preload.InvoiceSeriesPreload.Bands(1, map, report);
            return [.. bands.Select(b => (b.Kind, b.First, b.Last)), .. report.Problems.Select(p => (SeriesKind.Standard, -1L, (long?)null))];
        }

        Assert.Equal<(SeriesKind, long, long?)>([(SeriesKind.Standard, 1, 499_999), (SeriesKind.ExpensesOnly, 500_000, 899_999), (SeriesKind.ForeignCurrency, 900_000, 1_399_999)],
            Bands(("DIFNUMFATINTER", "S"), ("NUMINIFATINTER", "900000"), ("DIFNUMFATDESP", "S"), ("NUMINIFATDESP", "500000")));
        // Expenses not apart, its start left at 0: the foreign-currency band is open-ended.
        Assert.Equal<(SeriesKind, long, long?)>([(SeriesKind.Standard, 1, 899_999), (SeriesKind.ForeignCurrency, 900_000, (long?)null)],
            Bands(("DIFNUMFATINTER", "S"), ("NUMINIFATINTER", "900000"), ("DIFNUMFATDESP", "N"), ("NUMINIFATDESP", "0")));
        Assert.Equal<(SeriesKind, long, long?)>([(SeriesKind.Standard, 1, 499_999), (SeriesKind.ExpensesOnly, 500_000, (long?)null)],
            Bands(("DIFNUMFATINTER", "N"), ("NUMINIFATINTER", "0"), ("DIFNUMFATDESP", "S"), ("NUMINIFATDESP", "500000")));
        // Both apart but one start is 0: SISJURI can't tell that band from the standard one; a Problem, the standard series only.
        Assert.Equal<(SeriesKind, long, long?)>([(SeriesKind.Standard, 1, (long?)null), (SeriesKind.Standard, -1, (long?)null)],
            Bands(("DIFNUMFATINTER", "S"), ("NUMINIFATINTER", "900000"), ("DIFNUMFATDESP", "S"), ("NUMINIFATDESP", "0")));
    }

    [Fact]
    public void Month_closing_dates_are_reported_only_when_the_firm_or_an_office_uses_them()
    {
        static bool Uses(string? general, params (long Office, string Value)[] offices) =>
            LegalDesk.Modules.Billing.Preload.InvoiceSeriesPreload.UsesMonthClosing((general, offices.ToDictionary(o => o.Office, o => o.Value)));

        Assert.False(LegalDesk.Modules.Billing.Preload.InvoiceSeriesPreload.UsesMonthClosing(null)); // the preference absent
        Assert.False(Uses(null));
        Assert.False(Uses("N"));
        Assert.False(Uses(" n "));
        Assert.False(Uses(""));
        Assert.True(Uses("S"));
        Assert.True(Uses(" s "));
        Assert.True(Uses("N", (2, "S"))); // one office's exception only
        Assert.False(Uses("N", (2, "N")));
    }
}
