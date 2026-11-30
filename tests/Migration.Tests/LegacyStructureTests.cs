using System.Runtime.CompilerServices;
using LegalDesk.Host.Migration;

namespace LegalDesk.Migration.Tests;

/// <summary>The structure command reads Oracle's dictionary views only, never a table's rows. No legacy database needed.</summary>
public sealed class LegacyStructureTests
{
    [Fact]
    public void Every_structure_query_reads_only_whitelisted_dictionary_views()
    {
        Assert.NotEmpty(LegacyStructure.Queries);
        foreach (var sql in LegacyStructure.Queries)
        {
            var sources = LegacyStructure.SourcesOf(sql);
            Assert.NotEmpty(sources);
            Assert.All(sources, s => Assert.Contains(s, LegacyStructure.DictionaryViews));
            LegacyStructure.EnsureDictionaryOnly(sql); // does not throw
        }

        Assert.All(LegacyStructure.DictionaryViews, v => Assert.StartsWith("ALL_", v, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("SELECT * FROM ldesk.cad_cliente")]
    [InlineData("SELECT text FROM all_source JOIN cad_caso c ON 1 = 1")]
    [InlineData("SELECT text FROM all_source s, cad_caso c")]
    [InlineData("SELECT text FROM all_source WHERE name IN (SELECT nome FROM cad_pessoa)")]
    [InlineData("SELECT text FROM all_source; DELETE FROM all_source")]
    [InlineData("SELECT 1 FROM dual")]
    public void Any_other_source_is_refused(string sql) =>
        Assert.Throws<InvalidOperationException>(() => LegacyStructure.EnsureDictionaryOnly(sql));

    [Fact]
    public async Task Prints_source_and_table_structure_and_masks_personal_data()
    {
        var executed = new List<string>();
        async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Query(
            string sql, IReadOnlyDictionary<string, object?> p, [EnumeratorCancellation] CancellationToken ct)
        {
            executed.Add(sql);
            await Task.CompletedTask;
            IEnumerable<Dictionary<string, object?>> rows = sql switch
            {
                LegacyStructure.ObjectsSql when (string?)p["name"] == "FN_X" =>
                    [new() { ["OWNER"] = "SSJR", ["OBJECT_TYPE"] = "FUNCTION", ["STATUS"] = "VALID", ["LAST_DDL_TIME"] = new DateTime(2020, 1, 2) }],
                LegacyStructure.ObjectsSql when (string?)p["name"] == "T_X" =>
                    [new() { ["OWNER"] = "LDESK", ["OBJECT_TYPE"] = "TABLE", ["STATUS"] = "VALID", ["LAST_DDL_TIME"] = null }],
                LegacyStructure.SourceSql =>
                [
                    new() { ["TEXT"] = "FUNCTION fn_x RETURN NUMBER IS\n" },
                    new() { ["TEXT"] = "  -- ask dev@example.com\n" },
                    new() { ["TEXT"] = "BEGIN RETURN 1; END;\n" },
                ],
                LegacyStructure.ColumnsSql =>
                [
                    new() { ["COLUMN_NAME"] = "ID", ["DATA_TYPE"] = "NUMBER", ["DATA_PRECISION"] = 10m, ["DATA_SCALE"] = 0m, ["NULLABLE"] = "N" },
                    new() { ["COLUMN_NAME"] = "VALOR", ["DATA_TYPE"] = "NUMBER", ["DATA_PRECISION"] = 18m, ["DATA_SCALE"] = 2m, ["NULLABLE"] = "Y", ["DATA_DEFAULT"] = "0 ", ["COMMENTS"] = "Valor corrigido" },
                ],
                LegacyStructure.ConstraintsSql =>
                [
                    new() { ["CONSTRAINT_NAME"] = "PK_T_X", ["CONSTRAINT_TYPE"] = "P", ["STATUS"] = "ENABLED", ["COLUMN_NAME"] = "ID" },
                ],
                LegacyStructure.IndexesSql =>
                [
                    new() { ["OWNER"] = "LDESK", ["INDEX_NAME"] = "IX_T_X", ["UNIQUENESS"] = "NONUNIQUE", ["INDEX_TYPE"] = "NORMAL", ["COLUMN_NAME"] = "VALOR", ["DESCEND"] = "DESC" },
                ],
                _ => [],
            };
            foreach (var row in rows)
            {
                foreach (var column in new[] { "DATA_LENGTH", "DATA_PRECISION", "DATA_SCALE", "CHAR_LENGTH", "CHAR_USED", "DATA_DEFAULT", "COMMENTS", "SEARCH_CONDITION", "DELETE_RULE", "R_OWNER", "R_TABLE_NAME", "R_CONSTRAINT_NAME", "COLUMN_EXPRESSION" })
                {
                    row.TryAdd(column, null);
                }

                yield return row;
            }
        }

        var output = new StringWriter();
        await new LegacyStructure(Query).WriteAsync(["ssjr.fn_x", "T_X", "NOPE", "BAD NAME;"], output, new HashSet<string>(), CancellationToken.None);
        var text = output.ToString();

        Assert.Contains("== FUNCTION SSJR.FN_X (VALID, last DDL 2020-01-02 00:00)", text, StringComparison.Ordinal);
        Assert.Contains("BEGIN RETURN 1; END;", text, StringComparison.Ordinal);
        Assert.Contains("-- ask [masked]", text, StringComparison.Ordinal);
        Assert.DoesNotContain("@example.com", text, StringComparison.Ordinal);
        Assert.Contains("== TABLE LDESK.T_X", text, StringComparison.Ordinal);
        Assert.Contains("VALOR  NUMBER(18,2) DEFAULT 0  -- Valor corrigido", text, StringComparison.Ordinal);
        Assert.Contains("PK_T_X  PRIMARY KEY (ID)", text, StringComparison.Ordinal);
        Assert.Contains("LDESK.IX_T_X  NONUNIQUE NORMAL (VALOR DESC)", text, StringComparison.Ordinal);
        Assert.Contains("== NOPE: not found", text, StringComparison.Ordinal);
        Assert.Contains("not a valid object name", text, StringComparison.Ordinal);
        Assert.All(executed, sql => Assert.Contains(sql, LegacyStructure.Queries));
    }
}
