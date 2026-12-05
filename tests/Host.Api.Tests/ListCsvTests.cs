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

    private enum Stage { Active }

    [Fact]
    public async Task Headers_yes_no_and_enum_labels_follow_the_requester_s_language_and_the_columns_keep_their_order()
    {
        async Task<string> WriteAsync(ListCsvLanguage language)
        {
            var stream = new MemoryStream();
            await ListCsv.WriteAsync(stream, ListCsv.From([1]), [("code", n => n), ("active", _ => true), ("opened_on", _ => new DateOnly(2026, 11, 30)), ("purposes", _ => new[] { LegalDesk.Modules.TimeExpense.Contracts.WorkGroupPurpose.TimeEntries, LegalDesk.Modules.TimeExpense.Contracts.WorkGroupPurpose.Expenses })],
                TestContext.Current.CancellationToken, language: language);
            return System.Text.Encoding.UTF8.GetString(stream.ToArray()[3..]);
        }

        Assert.Equal("\"Código\";\"Ativo\";\"Data de abertura\";\"Módulos\"\r\n\"1\";\"Sim\";\"2026-11-30\";\"Timesheet (horas), Despesas\"\r\n", await WriteAsync(ListCsvLanguage.For("pt-BR")));
        Assert.Equal("\"Code\";\"Active\";\"Opened on\";\"Modules\"\r\n\"1\";\"Yes\";\"2026-11-30\";\"Time entries, Expenses\"\r\n", await WriteAsync(ListCsvLanguage.For("en")));
        Assert.StartsWith("\"Código\";\"Activo\"", await WriteAsync(ListCsvLanguage.For("es")), StringComparison.Ordinal);
        Assert.Equal("code;active;opened_on;purposes\r\n\"1\";\"true\";\"2026-11-30\";\"TimeEntries Expenses\"\r\n", await WriteAsync(ListCsvLanguage.Machine));
        Assert.Equal("Active", ListCsvLanguage.For("pt-BR").Label(Stage.Active)); // an enum without words keeps its name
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

    /// <summary>Every column an export declares (<c>ListExport.Of(…, [("key", …)])</c>) has words in the three languages.</summary>
    [Fact]
    public void Every_export_column_has_a_header_in_each_language()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "LegalDesk.sln")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        var headers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root.FullName, "src"), "*.cs", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            if (!text.Contains("ListExport.Of(", StringComparison.Ordinal) && !text.Contains("columns.AddRange(", StringComparison.Ordinal))
            {
                continue;
            }

            // A column is ("snake_key", row => …); list fields use camelCase keys, so snake_case or one lower-case word only.
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text, @"(?<![A-Za-z])\(""([a-z][a-z0-9_]*)"",\s*\w+\s*=>"))
            {
                headers.Add(m.Groups[1].Value);
            }
        }

        Assert.True(headers.Count > 50, $"found {headers.Count} columns");
        Assert.Empty(headers.Where(h => !ListCsvLanguage.Knows(h)).Order(StringComparer.Ordinal));
    }

    /// <summary>Every enum value an export writes has a label.</summary>
    [Fact]
    public void Every_exported_enum_value_has_a_label()
    {
        Enum[] values =
        [
            .. Enum.GetValues<LegalDesk.Modules.Legal.Domain.ClientStage>().Cast<Enum>(),
            .. Enum.GetValues<LegalDesk.Modules.Legal.Domain.OpenStatus>().Cast<Enum>(),
            .. Enum.GetValues<LegalDesk.Modules.TimeExpense.Domain.BillingStatus>().Cast<Enum>(),
            .. Enum.GetValues<LegalDesk.Modules.TimeExpense.Domain.ApprovalStatus>().Cast<Enum>(),
            .. Enum.GetValues<LegalDesk.Modules.TimeExpense.Domain.ProfessionalStatus>().Cast<Enum>(),
            .. Enum.GetValues<LegalDesk.Modules.Billing.Domain.ArrangementStatus>().Cast<Enum>(),
            .. Enum.GetValues<LegalDesk.Modules.Billing.Domain.BillingMethod>().Cast<Enum>(),
            .. Enum.GetValues<LegalDesk.Platform.Exports.Domain.ExportState>().Cast<Enum>(),
            .. Enum.GetValues<LegalDesk.Platform.DataIssues.Contracts.DataIssueStatus>().Cast<Enum>(),
            .. Enum.GetValues<LegalDesk.Modules.TimeExpense.Contracts.WorkGroupPurpose>().Cast<Enum>(),
            .. Enum.GetValues<LegalDesk.Modules.TimeExpense.Contracts.WorkGroupRight>().Cast<Enum>(),
            .. Enum.GetValues<LegalDesk.Modules.Billing.Domain.BillingIssueState>().Cast<Enum>(),
            .. Enum.GetValues<LegalDesk.Modules.Billing.Contracts.ItemKind>().Cast<Enum>(),
            .. Enum.GetValues<LegalDesk.Modules.Billing.Domain.FixedFeeCorrection>().Cast<Enum>(),
            .. Enum.GetValues<LegalDesk.Modules.Billing.Domain.AllowanceKind>().Cast<Enum>(),
            .. Enum.GetValues<LegalDesk.Modules.Billing.Domain.MinimumVariant>().Cast<Enum>(),
            .. Enum.GetValues<LegalDesk.Modules.Billing.Domain.RateScope>().Cast<Enum>(),
            .. Enum.GetValues<LegalDesk.Modules.Billing.Domain.RateTarget>().Cast<Enum>(),
            .. Enum.GetValues<LegalDesk.Modules.Billing.Domain.RateAdjustment>().Cast<Enum>(),
            .. Enum.GetValues<LegalDesk.Modules.Billing.Domain.RateCombine>().Cast<Enum>(),
            .. Enum.GetValues<LegalDesk.Modules.Billing.Domain.PrebillState>().Cast<Enum>(),
            .. Enum.GetValues<LegalDesk.Modules.Billing.Domain.PrebillLineKind>().Cast<Enum>(),
            .. Enum.GetValues<LegalDesk.Modules.Billing.Domain.InvoiceState>().Cast<Enum>(),
            .. Enum.GetValues<LegalDesk.Modules.Billing.Domain.SeriesKind>().Cast<Enum>(),
        ];
        Assert.Empty(values.Where(v => !ListCsvLanguage.KnowsValue(v)).Select(v => $"{v.GetType().Name}.{v}"));
    }
}
