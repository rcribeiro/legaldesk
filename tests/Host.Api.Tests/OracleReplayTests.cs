namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The pure parts of Oracle replay (<see cref="OracleReplay"/>): which tables load from the template instead of their data
/// statements, and how a statement is written as a PL/SQL string. <c>ReplayedMigrationsTests</c> runs the whole on Oracle.
/// </summary>
public sealed class OracleReplayTests
{
    private static readonly string[] Localities =
    [
        "CREATE TABLE \"COUNTRY\" (\"ISO_CODE\" NVARCHAR2(2) NOT NULL, CONSTRAINT \"PK_COUNTRY\" PRIMARY KEY (\"ISO_CODE\"))",
        "CREATE TABLE \"STATE\" (\"UF\" NVARCHAR2(2) NOT NULL, CONSTRAINT \"PK_STATE\" PRIMARY KEY (\"UF\"))",
        "CREATE TABLE \"MUNICIPALITY\" (\"IBGE_CODE\" NUMBER(10), \"UF\" NVARCHAR2(2), CONSTRAINT \"FK_MUNICIPALITY_STATE_UF\" FOREIGN KEY (\"UF\") REFERENCES \"STATE\" (\"UF\"))",
        "CREATE INDEX \"IX_MUNICIPALITY_UF\" ON \"MUNICIPALITY\" (\"UF\")",
        "MERGE INTO COUNTRY t USING (SELECT 'BR' AS ISO_CODE FROM DUAL) s ON (t.ISO_CODE = s.ISO_CODE) WHEN NOT MATCHED THEN INSERT (ISO_CODE) VALUES (s.ISO_CODE)",
        "MERGE INTO STATE t USING (SELECT 'SP' AS UF FROM DUAL) s ON (t.UF = s.UF) WHEN NOT MATCHED THEN INSERT (UF) VALUES (s.UF)",
        "UPDATE MUNICIPALITY SET ACTIVE = 0",
        "MERGE INTO MUNICIPALITY t USING (SELECT 3550308 AS IBGE_CODE, 'SP' AS UF FROM DUAL) s ON (t.IBGE_CODE = s.IBGE_CODE) WHEN NOT MATCHED THEN INSERT (IBGE_CODE, UF) VALUES (s.IBGE_CODE, s.UF)",
        "INSERT INTO \"__ef_migrations_localities\" (\"MigrationId\", \"ProductVersion\") VALUES (N'20261129030053_Initial', N'10.0.0')",
    ];

    [Fact]
    public void Tables_created_then_filled_load_from_the_template_parents_first_and_only_their_data_statements_are_left_out()
    {
        var (tables, targets, kept) = OracleReplay.Eligible(Localities);

        Assert.Equal(["COUNTRY", "STATE", "MUNICIPALITY"], tables);
        Assert.Empty(kept);
        Assert.Equal([null, null, null, null, "COUNTRY", "STATE", "MUNICIPALITY", "MUNICIPALITY", "__ef_migrations_localities"], targets);
    }

    [Theory]
    [InlineData("ALTER TABLE \"MUNICIPALITY\" ADD \"SEARCH_NAME\" NVARCHAR2(200)")] // DDL after the data
    [InlineData("BEGIN UPDATE MUNICIPALITY SET UF = UF; END;")] // a PL/SQL block may write it
    [InlineData("INSERT INTO \"OFFICE\" SELECT IBGE_CODE FROM MUNICIPALITY")] // another table's data read from it
    public void A_table_another_statement_names_after_its_data_keeps_the_whole_modules_statements(string after)
    {
        var (_, _, kept) = OracleReplay.Eligible([.. Localities, after]);

        Assert.Equal(["MUNICIPALITY kept (named by another statement)"], kept);
    }

    [Fact]
    public void A_PL_SQL_block_naming_the_table_before_its_data_keeps_it_but_DDL_there_does_not()
    {
        string[] block = [.. Localities[..4], "BEGIN INSERT INTO \"STATE\" VALUES ('RJ'); END;", .. Localities[4..]];

        Assert.Equal(["STATE kept (named by another statement)"], OracleReplay.Eligible(block).Kept);
        Assert.Empty(OracleReplay.Eligible(Localities).Kept); // the CREATE INDEX on MUNICIPALITY before its data is fine
    }

    [Fact]
    public void Data_statements_on_tables_of_earlier_modules_stay_in_the_replay()
    {
        var (tables, _, kept) = OracleReplay.Eligible(["INSERT INTO \"PROFILE_PERMISSION\" (\"PROFILE_ID\", \"PERMISSION\") VALUES (1, 'invoices.issue')"]);

        Assert.Empty(tables);
        Assert.Empty(kept);
    }

    [Theory]
    [InlineData("CREATE TABLE \"T\" (\"A\" NUMBER)")]
    [InlineData("INSERT INTO T VALUES (q'~it''s~')")] // the first delimiter's closing ~' is in the text
    [InlineData("UPDATE T SET A = ']' || '~' || '}' || '>'")]
    [InlineData("SELECT N'São Paulo \U0001F600' FROM DUAL")]
    public void A_statement_is_written_as_a_PL_SQL_string_that_reads_back_exactly(string sql)
    {
        Assert.Equal(sql, ReadBack(OracleReplay.Literal(sql)));
    }

    [Fact]
    public void A_long_statement_is_joined_from_pieces_a_PL_SQL_literal_holds_without_splitting_a_character()
    {
        var sql = string.Concat(Enumerable.Repeat("SELECT N'\U0001F600 Brasília' FROM DUAL UNION ALL ", 900)) + "SELECT 1 FROM DUAL";

        var literal = OracleReplay.Literal(sql);

        Assert.StartsWith("TO_CLOB(q'", literal, StringComparison.Ordinal);
        Assert.Equal(sql, ReadBack(literal));
        Assert.True(Pieces(literal).Count > 1);
        Assert.All(Pieces(literal), p => Assert.False(char.IsHighSurrogate(p[^1]), "a piece ends inside a character"));
    }

    [Fact]
    public void Blocks_run_the_statements_in_order_a_few_hundred_per_round_trip()
    {
        var statements = Enumerable.Range(1, 700).Select(i => $"CREATE TABLE \"T{i}\" (\"A\" NUMBER)").ToList();

        var blocks = OracleReplay.Blocks(statements).ToList();

        Assert.Equal([(0, 300), (300, 300), (600, 100)], blocks.Select(b => (b.First, b.Count)));
        Assert.All(blocks, b => Assert.StartsWith("DECLARE n PLS_INTEGER := 0;\nBEGIN\n", b.Block, StringComparison.Ordinal));
        Assert.Contains("RAISE_APPLICATION_ERROR(-20999, 'replayed statement ' || n || ': ' || SQLERRM)", blocks[0].Block, StringComparison.Ordinal);
        Assert.True(blocks[1].Block.IndexOf("T301\"", StringComparison.Ordinal) < blocks[1].Block.IndexOf("T302\"", StringComparison.Ordinal));
    }

    /// <summary>Reads a PL/SQL string expression of q-quoted pieces (optionally TO_CLOB(...) || ...) back to its text.</summary>
    private static string ReadBack(string expression) => string.Concat(Pieces(expression));

    private static List<string> Pieces(string expression)
    {
        var pieces = new List<string>();
        var i = 0;
        while (expression.IndexOf("q'", i, StringComparison.Ordinal) is var start and >= 0)
        {
            var open = expression[start + 2];
            var close = open switch { '[' => ']', '{' => '}', '<' => '>', '(' => ')', _ => open };
            var end = expression.IndexOf(close + "'", start + 3, StringComparison.Ordinal);
            pieces.Add(expression[(start + 3)..end]);
            i = end + 2;
        }

        return pieces;
    }
}
