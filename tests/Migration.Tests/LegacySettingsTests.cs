using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using LegalDesk.Host.Migration;
using LegalDesk.TestSupport;

namespace LegalDesk.Migration.Tests;

/// <summary>
/// `make legacy-settings` (LegacySettings): named preferences as aggregates only (ADR-0025): the global value and value → count
/// of their exceptions, never a Client, User, Profile or screen code.
/// </summary>
public sealed partial class LegacySettingsTests(LegacyOracleFixture legacy)
{
    [Fact]
    public void Every_settings_query_reads_only_the_preference_tables_and_selects_no_code()
    {
        var settings = new LegacySettings((_, _, _) => throw new InvalidOperationException());
        foreach (var template in LegacySettings.Queries)
        {
            var sql = settings.Sql(template);
            var tables = SourceTable().Matches(sql).Select(m => m.Groups["table"].Value).ToList();
            Assert.NotEmpty(tables);
            Assert.All(tables, t => Assert.Contains(t, LegacySettings.Tables));
            Assert.StartsWith("SELECT", sql.TrimStart(), StringComparison.OrdinalIgnoreCase);
            Assert.Contains("GROUP BY", sql, StringComparison.OrdinalIgnoreCase); // aggregates, never single rows
            Assert.Contains("= :key", sql, StringComparison.Ordinal); // the key is a bind parameter
            var selected = sql[..Regex.Match(sql, @"\sFROM\s", RegexOptions.IgnoreCase).Index]; // the select list (queries span lines)
            Assert.DoesNotMatch(CodeColumn(), Regex.Replace(selected, "'[^']*'", "''")); // labels like 'CODIGO1' are text, not columns
            Assert.DoesNotContain(";", sql, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Prints_global_values_and_exception_counts_masks_personal_data_and_hides_record_ids()
    {
        async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Query(
            string sql, IReadOnlyDictionary<string, object?> p, [EnumeratorCancellation] CancellationToken ct)
        {
            await Task.CompletedTask;
            var key = (string?)p["key"];
            IEnumerable<Dictionary<string, object?>> rows = (sql, key) switch
            {
                (_, "SUGVENCNAC") when sql.Contains("cad_prefexcecao", StringComparison.Ordinal) =>
                [
                    new() { ["NIVEL"] = "CODIGO1", ["VALOR"] = "15", ["N"] = 2m },
                    new() { ["NIVEL"] = "CODIGO1", ["VALOR"] = "dono@example.com", ["N"] = 1m },
                    new() { ["NIVEL"] = "CODIGO1+CODIGO2", ["VALOR"] = null, ["N"] = 1m },
                ],
                (_, "SUGVENCNAC") when sql.Contains("cad_preferencia p WHERE", StringComparison.Ordinal) =>
                    [new() { ["VALOR"] = "10", ["EXCECAO"] = "S", ["N"] = 1m }],
                (_, "CLIENTE_TEMPOCOMP") when sql.Contains("sis_preferencia p ", StringComparison.Ordinal) =>
                    [new() { ["VALOR"] = "c-acme-01", ["TIPO"] = "L", ["N"] = 1m }],
                (_, "CLIENTE_TEMPOCOMP") when sql.Contains("sis_preferencia_perfil", StringComparison.Ordinal) =>
                    [new() { ["VALOR"] = "c-acme-02", ["N"] = 3m }],
                (_, "CLIENTE_TEMPOCOMP") when sql.Contains("sis_preferencia_tela", StringComparison.Ordinal) =>
                    throw new MissingTable("ORA-00942: table or view \"LDESK\".\"SIS_PREFERENCIA_TELA\" does not exist"),
                _ => [],
            };
            foreach (var row in rows)
            {
                yield return row;
            }
        }

        var text = new StringWriter();
        await new LegacySettings(Query).WriteAsync(["sugvencnac", "CLIENTE_TEMPOCOMP", "x'; DROP"], text, new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero), TestContext.Current.CancellationToken);
        var output = text.ToString();

        Assert.Contains("SUGVENCNAC", output, StringComparison.Ordinal);
        Assert.Contains("SISJURI SSJR.CAD_PREFERENCIA: global \"10\" × 1; exceptions allowed: S", output, StringComparison.Ordinal);
        Assert.Contains("per CODIGO1 (the Client, for CAD_FN_PREFERENCIA): \"15\" × 2, \"[masked]\" × 1", output, StringComparison.Ordinal);
        Assert.Contains("per CODIGO1 + CODIGO2: (empty) × 1", output, StringComparison.Ordinal);
        Assert.Contains("LegalDesk 12 LDESK.SIS_PREFERENCIA: not present", output, StringComparison.Ordinal);
        Assert.Contains("LegalDesk 12 LDESK.SIS_PREFERENCIA: global (a record id) × 1", output, StringComparison.Ordinal);
        Assert.Contains("per Profile: (a record id) × 3", output, StringComparison.Ordinal);
        Assert.Contains("per screen: not readable (ORA-00942)", output, StringComparison.Ordinal);
        Assert.Contains("x'; DROP: not a preference name", output, StringComparison.Ordinal);
        Assert.DoesNotContain("c-acme", output, StringComparison.Ordinal);
        Assert.DoesNotContain("example.com", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reads_SISJURI_and_LegalDesk_12_preferences_from_the_synthetic_legacy_database()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var source = new OracleLegacySource(legacy.ConnectionString, "LDESK");
        var text = new StringWriter();
        await new LegacySettings(source.QueryAsync).WriteAsync(
            ["SUGVENCNAC", "SUGVENCINTER", "VINCTSFATFIXO", "LD_BACKOFFICE", "CLIENTE_TEMPOCOMP", "PERIODO_TS_FIXO"], text, new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero), TestContext.Current.CancellationToken);
        var output = text.ToString();

        Assert.Contains("SISJURI SSJR.CAD_PREFERENCIA: global \"10\" × 1; exceptions allowed: S", output, StringComparison.Ordinal);
        Assert.Contains("per CODIGO1 (the Client, for CAD_FN_PREFERENCIA): \"15\" × 2, \"5\" × 1", output, StringComparison.Ordinal);
        Assert.Contains("per CODIGO1 + CODIGO2: \"20\" × 1", output, StringComparison.Ordinal);
        Assert.Contains("SISJURI SSJR.CAD_PREFERENCIA: global \"30\" × 1; exceptions allowed: S", output, StringComparison.Ordinal);
        Assert.Contains("\"S\" × 1 (ignored: the preference doesn't allow exceptions)", output, StringComparison.Ordinal); // VINCTSFATFIXO
        Assert.Contains("LegalDesk 12 LDESK.SIS_PREFERENCIA: global \"L\" × 1 (one row per licence)", output, StringComparison.Ordinal);
        Assert.Contains("per Profile: \"S\" × 1", output, StringComparison.Ordinal);
        Assert.Contains("per User: not readable (ORA-00942)", output, StringComparison.Ordinal); // the synthetic copy has no such table
        Assert.Contains("per Profile: (a record id) × 1", output, StringComparison.Ordinal); // CLIENTE_TEMPOCOMP is a lookup
        Assert.DoesNotContain("c-acme", output, StringComparison.Ordinal);
        Assert.DoesNotContain("101", output, StringComparison.Ordinal); // Client codes of the exceptions never appear
        Assert.DoesNotContain("0001", output, StringComparison.Ordinal);
        var unknown = output[output.IndexOf("PERIODO_TS_FIXO", StringComparison.Ordinal)..];
        Assert.Contains("SISJURI SSJR.CAD_PREFERENCIA: not present", unknown, StringComparison.Ordinal);
        Assert.Contains("LegalDesk 12 LDESK.SIS_PREFERENCIA: not present", unknown, StringComparison.Ordinal);
    }

    /// <summary>What ODP.NET throws for a table the login can't see (OracleException has no public constructor).</summary>
    private sealed class MissingTable(string message) : System.Data.Common.DbException(message);

    [GeneratedRegex(@"(?:FROM|JOIN)\s+[A-Z0-9_]+\.(?<table>[A-Za-z0-9_]+)", RegexOptions.IgnoreCase)]
    private static partial Regex SourceTable();

    [GeneratedRegex(@"\b(codigo1|id_perfil|id_usuario|id_modelotela|cod_cliente|id_preferencia_\w+)\b", RegexOptions.IgnoreCase)]
    private static partial Regex CodeColumn();
}
