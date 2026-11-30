using LegalDesk.Modules.Legal.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Performance.Tests;

/// <summary>
/// A synthetic Tenant at the sizes of docs/specs/matter-search.md, "Volumes and performance" (pilot, large, design limit),
/// written set-based in SQL so 3 million Matters load in minutes. Every name and title is made of invented syllables plus a few
/// common words, never legacy or real data (ADR-0015). One Client in ten has the surname SILVA (the spec's worst case: a
/// common word with far more Matters than one keystroke reads), 100 Clients hold a tenth of all Matters (large clients), and
/// Client 1 one Matter in twenty (150,000 at the design limit: the largest Client a chip lists).
/// </summary>
internal sealed record SyntheticVolume(string Name, int Clients, int Matters)
{
    public static readonly SyntheticVolume Pilot = new("pilot", 10_000, 50_000);
    public static readonly SyntheticVolume Large = new("large", 100_000, 500_000);
    public static readonly SyntheticVolume Limit = new("limit", 500_000, 3_000_000);

    public static SyntheticVolume FromEnvironment() =>
        (Environment.GetEnvironmentVariable("LEGALDESK_PERF_SIZE") ?? "pilot").ToLowerInvariant() switch
        {
            "limit" => Limit,
            "large" => Large,
            _ => Pilot,
        };

    private static readonly string[] Syllables =
        ["BA", "CA", "DE", "FI", "GO", "LU", "MA", "NE", "PI", "RO", "SA", "TE", "VI", "XO", "ZU", "BRA", "CRI", "DRO", "FLA", "TRI"];

    /// <summary>8,000 invented words of three syllables.</summary>
    public static readonly IReadOnlyList<string> Words =
        (from a in Syllables from b in Syllables from c in Syllables select a + b + c).ToList();

    /// <summary>Surnames (0-9) and title words (10-19) that many rows share.</summary>
    public static readonly IReadOnlyList<string> Common =
    [
        "SILVA", "SOUZA", "OLIVEIRA", "SANTOS", "PEREIRA", "COSTA", "RODRIGUES", "ALMEIDA", "NASCIMENTO", "LIMA",
        "TRABALHISTA", "CONTRATO", "CONSULTORIA", "REVISIONAL", "INDENIZACAO", "TRIBUTARIO", "SOCIETARIO", "INVENTARIO", "COBRANCA", "PARECER",
    ];

    public int V => Words.Count;

    /// <summary>The Client of Matter <paramref name="g"/> (1-based), as the SQL computes it.</summary>
    public int ClientOf(long g) => g % 20 == 0 ? 1 : g % 10 == 0 ? (int)(g / 10 % 100) + 1 : (int)(g % Clients) + 1;

    /// <summary>The words of Matter <paramref name="g"/>'s title, as the SQL writes it.</summary>
    public string[] TitleOf(long g) =>
        [Common[10 + (int)(g % 10)], Words[(int)(g * 7919 % V)], Words[(int)(g * 104729 % V)], Words[(int)(g * 15485863 % V)], g.ToString(System.Globalization.CultureInfo.InvariantCulture)];

    /// <summary>The words of Client <paramref name="c"/>'s name.</summary>
    public string[] NameOf(long c) => [Words[(int)(c * 31 % V)], Words[(int)(c * 131 % V)], Common[(int)(c % 10)]];

    public async Task LoadAsync(LegalDbContext db, bool oracle, CancellationToken ct)
    {
        db.Database.SetCommandTimeout(TimeSpan.FromHours(2));
        await db.Database.ExecuteSqlRawAsync(oracle
            ? "CREATE TABLE PERF_WORD (N NUMBER(10) PRIMARY KEY, WORD NVARCHAR2(40) NOT NULL)"
            : "CREATE TABLE perf_word (n integer PRIMARY KEY, word varchar(40) NOT NULL)", ct);
        var all = Words.Select((w, i) => (i, w)).Concat(Common.Select((w, i) => (100_000 + i, w))).ToList();
        foreach (var chunk in all.Chunk(500))
        {
            var rows = oracle
                ? "INSERT ALL " + string.Join(" ", chunk.Select(x => $"INTO PERF_WORD (N, WORD) VALUES ({x.Item1}, '{x.Item2}')")) + " SELECT 1 FROM DUAL"
                : "INSERT INTO perf_word (n, word) VALUES " + string.Join(", ", chunk.Select(x => $"({x.Item1}, '{x.Item2}')"));
            await db.Database.ExecuteSqlRawAsync(rows, ct);
        }

        foreach (var sql in oracle ? OracleSql() : PostgreSql())
        {
            await db.Database.ExecuteSqlRawAsync(sql, ct);
        }

        foreach (var sql in SearchTermsBackfill.Sql(oracle))
        {
            await db.Database.ExecuteSqlRawAsync(sql, ct);
        }

        await db.Database.ExecuteSqlRawAsync(oracle ? "BEGIN DBMS_STATS.GATHER_SCHEMA_STATS(USER); END;" : "ANALYZE", ct);
    }

    private string[] PostgreSql() =>
    [
        $"""
        INSERT INTO person (id, kind, name, name_search, tax_id, created_at, created_by, updated_at, updated_by, version, open_data_issues)
        SELECT md5('p' || g)::uuid, 'Company', nm, nm, lpad(g::text, 8, '0') || '000190', now(), 'perf', now(), 'perf', 0, 0
        FROM (SELECT g, a.word || ' ' || b.word || ' ' || s.word AS nm FROM generate_series(1, {Clients}) g
              JOIN perf_word a ON a.n = (g::bigint * 31) % {V} JOIN perf_word b ON b.n = (g::bigint * 131) % {V}
              JOIN perf_word s ON s.n = 100000 + g % 10) x
        """,
        $"""
        INSERT INTO client (id, accepts_new_matters, code, confidential, created_at, created_by, custom_fields, open_data_issues, opened_on, person_id, stage, status, updated_at, updated_by, version)
        SELECT md5('c' || g)::uuid, true, g::text, false, now(), 'perf', jsonb_build_object(), 0, DATE '2020-01-01', md5('p' || g)::uuid, 'Active', 'Open', now(), 'perf', 0
        FROM generate_series(1, {Clients}) g
        """,
        $"""
        INSERT INTO matter (id, active, client_id, confidential, created_at, created_by, custom_fields, expenses_blocked, normalized_title, matter_number,
                            open_data_issues, opened_on, status, time_entries_blocked, title, title_search, updated_at, updated_by, version)
        SELECT md5('m' || g)::uuid, true, md5('c' || cl)::uuid, false, now(), 'perf', jsonb_build_object(), false, lower(t),
               (row_number() OVER (PARTITION BY cl ORDER BY g))::text, 0, DATE '2020-01-01' + (g % 2000)::int,
               CASE WHEN g % 7 = 0 THEN 'Closed' ELSE 'Open' END, false, t, t, now(), 'perf', 0
        FROM (SELECT g, CASE WHEN g % 20 = 0 THEN 1 WHEN g % 10 = 0 THEN (g / 10) % 100 + 1 ELSE g % {Clients} + 1 END AS cl,
                     k.word || ' ' || a.word || ' ' || b.word || ' ' || c.word || ' ' || g AS t
              FROM generate_series(1::bigint, {Matters}) g
              JOIN perf_word k ON k.n = 100010 + g % 10 JOIN perf_word a ON a.n = (g * 7919) % {V}
              JOIN perf_word b ON b.n = (g * 104729) % {V} JOIN perf_word c ON c.n = (g * 15485863) % {V}) x
        """,
    ];

    private string Generator(int rows) =>
        $"(SELECT (a.N - 1) * 1000 + b.N AS G FROM (SELECT LEVEL N FROM DUAL CONNECT BY LEVEL <= {rows / 1000 + 1}) a CROSS JOIN (SELECT LEVEL N FROM DUAL CONNECT BY LEVEL <= 1000) b WHERE (a.N - 1) * 1000 + b.N <= {rows})";

    private string[] OracleSql() =>
    [
        $"""
        INSERT INTO PERSON (ID, KIND, NAME, NAME_SEARCH, TAX_ID, CREATED_AT, CREATED_BY, UPDATED_AT, UPDATED_BY, VERSION, OPEN_DATA_ISSUES)
        SELECT HEXTORAW(STANDARD_HASH('p' || G, 'MD5')), 'Company', NM, NM, LPAD(G, 8, '0') || '000190', SYSTIMESTAMP, 'perf', SYSTIMESTAMP, 'perf', 0, 0
        FROM (SELECT g.G, a.WORD || ' ' || b.WORD || ' ' || s.WORD AS NM FROM {Generator(Clients)} g
              JOIN PERF_WORD a ON a.N = MOD(g.G * 31, {V}) JOIN PERF_WORD b ON b.N = MOD(g.G * 131, {V})
              JOIN PERF_WORD s ON s.N = 100000 + MOD(g.G, 10))
        """,
        $"""
        INSERT INTO CLIENT (ID, ACCEPTS_NEW_MATTERS, CODE, CONFIDENTIAL, CREATED_AT, CREATED_BY, CUSTOM_FIELDS, OPEN_DATA_ISSUES, OPENED_ON, PERSON_ID, STAGE, STATUS, UPDATED_AT, UPDATED_BY, VERSION)
        SELECT HEXTORAW(STANDARD_HASH('c' || G, 'MD5')), 1, TO_CHAR(G), 0, SYSTIMESTAMP, 'perf', JSON_OBJECT(), 0, '2020-01-01', HEXTORAW(STANDARD_HASH('p' || G, 'MD5')), 'Active', 'Open', SYSTIMESTAMP, 'perf', 0
        FROM {Generator(Clients)}
        """,
        $"""
        INSERT INTO MATTER (ID, ACTIVE, CLIENT_ID, CONFIDENTIAL, CREATED_AT, CREATED_BY, CUSTOM_FIELDS, EXPENSES_BLOCKED, NORMALIZED_TITLE, MATTER_NUMBER,
                            OPEN_DATA_ISSUES, OPENED_ON, STATUS, TIME_ENTRIES_BLOCKED, TITLE, TITLE_SEARCH, UPDATED_AT, UPDATED_BY, VERSION)
        SELECT HEXTORAW(STANDARD_HASH('m' || G, 'MD5')), 1, HEXTORAW(STANDARD_HASH('c' || CL, 'MD5')), 0, SYSTIMESTAMP, 'perf', JSON_OBJECT(), 0, LOWER(T),
               TO_CHAR(ROW_NUMBER() OVER (PARTITION BY CL ORDER BY G)), 0, TO_CHAR(DATE '2020-01-01' + MOD(G, 2000), 'YYYY-MM-DD'),
               CASE WHEN MOD(G, 7) = 0 THEN 'Closed' ELSE 'Open' END, 0, T, T, SYSTIMESTAMP, 'perf', 0
        FROM (SELECT g.G, CASE WHEN MOD(g.G, 20) = 0 THEN 1 WHEN MOD(g.G, 10) = 0 THEN MOD(TRUNC(g.G / 10), 100) + 1 ELSE MOD(g.G, {Clients}) + 1 END AS CL,
                     k.WORD || ' ' || a.WORD || ' ' || b.WORD || ' ' || c.WORD || ' ' || g.G AS T
              FROM {Generator(Matters)} g
              JOIN PERF_WORD k ON k.N = 100010 + MOD(g.G, 10) JOIN PERF_WORD a ON a.N = MOD(g.G * 7919, {V})
              JOIN PERF_WORD b ON b.N = MOD(g.G * 104729, {V}) JOIN PERF_WORD c ON c.N = MOD(g.G * 15485863, {V}))
        """,
    ];
}
