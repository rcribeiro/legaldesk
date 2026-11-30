using LegalDesk.Modules.Legal.Domain;

namespace LegalDesk.Legal.Tests;

/// <summary>The Matter Code format (ADR-0049, docs/specs/matter-numbering.md) and its key (ADR-0052).</summary>
public sealed class MatterCodeFormatTests
{
    [Theory]
    [InlineData("{client}/{number}", "1023", "7", "1023/7")]
    [InlineData("{client}-{number:3}", "1023", "7", "1023-007")]
    [InlineData("{number:6}", "2001", "104234", "104234")]
    [InlineData("CS-{client}.{number:2}", "45", "3", "CS-45.03")]
    [InlineData("{client}/{number:3}", "1023", "1500", "1023/1500")] // longer than the padding: kept
    [InlineData("{client}/{number:6}", "000123", "000045", "000123/000045")] // a migrated padded code stays as it is
    [InlineData("{client}/{number:4}", "1023", "A7", "1023/A7")] // an alphanumeric number is never padded
    public void A_format_writes_the_Matter_Code(string pattern, string client, string number, string code) =>
        Assert.Equal(code, MatterCodeFormat.Parse(pattern)!.Format(client, number));

    [Theory]
    [InlineData("{client}", "format-needs-number")]
    [InlineData("{number}{number}", "format-needs-number")]
    [InlineData("{client}{number}", "format-needs-separator")]
    [InlineData("{client}/{numero}", "format-invalid")]
    [InlineData("{client} {number}", "format-invalid")]
    [InlineData("{client}/{number:0}", "format-invalid")]
    [InlineData("", "format-invalid")]
    public void Bad_formats_are_refused(string pattern, string problem)
    {
        Assert.Null(MatterCodeFormat.TryParse(pattern, out var found));
        Assert.Equal(problem, found);
    }

    [Fact]
    public void A_format_without_the_client_is_valid_for_numbering_across_the_firm() =>
        Assert.False(MatterCodeFormat.Parse("{number:6}")!.HasClient);

    [Theory]
    [InlineData("1023/7", "1023/7")]
    [InlineData("1023-7", "1023/7")]
    [InlineData(" 1023 . 007 ", "1023/007")]
    [InlineData("cs-45.03", "CS/45/03")]
    public void The_key_reads_any_separator_as_one(string code, string key) => Assert.Equal(key, MatterCodeFormat.Key(code));

    [Fact]
    public void Codes_that_differ_only_where_the_separator_falls_keep_different_keys() =>
        Assert.NotEqual(MatterCodeFormat.Key("1023/7"), MatterCodeFormat.Key("102/37"));
}

/// <summary>The numbering scope a migration takes from the legacy preferences (ADR-0049 §6).</summary>
public sealed class NumberingScopeMappingTests
{
    [Theory]
    [InlineData(null, null, null, "client")] // nothing set: per Client, as both systems default
    [InlineData(null, "S", null, "client")]
    [InlineData(null, "N", null, "tenant")] // LegalDesk 12 CODIGO_CASO_CLIENTE = N
    [InlineData("L", "N", "S", "tenant")] // LegalDesk 12 as back-office: its own preference
    [InlineData("S", "N", "S", "client")] // SISJURI as back-office: NUMCASOCLI wins
    [InlineData("S", "S", "N", "tenant")]
    [InlineData("S", null, null, "client")] // NUMCASOCLI missing: S
    public void The_scope_follows_the_back_office_s_preference(string? backOffice, string? ld, string? sisjuri, string scope) =>
        Assert.Equal(scope, LegalDesk.Modules.Legal.Preload.NumberingSettingsPreload.ScopeOf(backOffice, ld, sisjuri));
}
