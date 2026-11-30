using LegalDesk.Platform.Tenancy.Contracts.Lists;

namespace LegalDesk.Host.Api.Tests;

/// <summary>CSV exports and search keys of the lists (docs/ux/list-parity.md).</summary>
public sealed class ListCsvTests
{
    [Theory]
    [InlineData("=1+1", "\"'=1+1\"")]
    [InlineData("+1", "\"'+1\"")]
    [InlineData("-1", "\"'-1\"")]
    [InlineData("@SUM(A1)", "\"'@SUM(A1)\"")]
    [InlineData("\tx", "\"'\tx\"")]
    [InlineData("\rx", "\"'\rx\"")]
    [InlineData("Say \"hi\"", "\"Say \"\"hi\"\"\"")]
    [InlineData("", "")]
    public void Text_that_looks_like_a_formula_is_neutralised_and_quotes_are_doubled(string value, string cell) =>
        Assert.Equal(cell, ListCsv.Cell(value));

    [Fact]
    public void Numbers_and_dates_are_written_the_same_in_every_language()
    {
        Assert.Equal("\"-1.5\"", ListCsv.Cell(-1.5m)); // a negative number is not text: no apostrophe
        Assert.Equal("\"2024-01-31\"", ListCsv.Cell(new DateOnly(2024, 1, 31)));
        Assert.Equal("\"true\"", ListCsv.Cell(true));
    }

    [Fact]
    public async Task An_export_streams_the_BOM_once_then_the_header_and_rows()
    {
        var stream = new MemoryStream();
        await ListCsv.WriteAsync(stream, ListCsv.From(Enumerable.Range(1, 1200)), [("n", n => n)], TestContext.Current.CancellationToken);
        var bytes = stream.ToArray();
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        Assert.NotEqual(0xEF, bytes[3]);
        var lines = System.Text.Encoding.UTF8.GetString(bytes[3..]).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(1201, lines.Length);
        Assert.Equal("\"1200\"", lines[^1]);
    }

    [Fact]
    public async Task Progress_is_reported_after_each_page_and_at_the_end()
    {
        using var stream = new MemoryStream();
        var heard = new List<long>();
        await ListCsv.WriteAsync(stream, ListCsv.From(Enumerable.Range(1, 4500)), [("n", n => n)], TestContext.Current.CancellationToken, n =>
        {
            heard.Add(n);
            return Task.CompletedTask;
        });
        Assert.Equal([2000L, 4000L, 4500L], heard);
    }

    [Fact]
    public async Task Pages_hold_at_most_their_size_in_order()
    {
        var pages = new List<IReadOnlyList<int>>();
        await foreach (var page in ListPages.ChunkAsync(ListCsv.From(Enumerable.Range(1, 5)), 2, TestContext.Current.CancellationToken))
        {
            pages.Add(page);
        }

        Assert.Equal([[1, 2], [3, 4], [5]], pages.Select(p => p.ToArray()));
    }

    [Theory]
    [InlineData("  José da Silva ", "JOSE DA SILVA")]
    [InlineData("Ávila & Cia.", "AVILA & CIA.")]
    [InlineData("çãõ", "CAO")]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void Search_keys_ignore_case_and_accents(string? text, string? key) => Assert.Equal(key, ListText.SearchKey(text));

    [Fact]
    public void The_backfill_maps_every_accented_letter_as_the_application_does()
    {
        var sql = ListText.BackfillSql("t", "a", "b", oracle: false);
        var literals = System.Text.RegularExpressions.Regex.Matches(sql, "'([^']*)'").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(literals[0].Length, literals[1].Length);
        for (var i = 0; i < literals[0].Length; i++)
        {
            Assert.Equal(ListText.SearchKey(literals[0][i].ToString()), ListText.SearchKey(literals[1][i].ToString()));
        }
    }
}
