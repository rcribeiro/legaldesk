using LegalDesk.Modules.Legal.Domain;

namespace LegalDesk.Modules.Legal.Infrastructure;

/// <summary>
/// Set-based SQL that fills the search terms of the Matters and Clients already in a Tenant (docs/specs/matter-search.md),
/// the same rule as <see cref="SearchTerms"/> on PostgreSQL and Oracle: the words of the stored search keys
/// (<c>title_search</c>, <c>name_search</c>, <c>trade_name_search</c>, already accent-free upper case), without one-letter
/// words and stop words, cut to 40 characters; the Matter number and client code without separators. A word with a letter
/// outside A-Z (rare after accents are removed) is split here and corrected the next time the application saves the row.
/// On Oracle each row generates exactly as many word positions as it has words (a LATERAL row generator), so the work is
/// the number of words, and no word is ever dropped whatever the title or name length. Released migrations call it: never
/// change the SQL it returns (a new rule means a new method and a new migration).
/// </summary>
public static class SearchTermsBackfill
{
    private static readonly string StopWords = string.Join(", ", SearchTerms.StopWords.Order(StringComparer.Ordinal).Select(w => $"'{w}'"));

    public static string[] Sql(bool oracle) => oracle ? Oracle() : PostgreSql();

    private static string[] PostgreSql() =>
    [
        $"""
        INSERT INTO matter_search_term (matter_id, term, client_id, source)
        SELECT matter_id, term, client_id, MAX(source) FROM (
          SELECT m.id AS matter_id, m.client_id, left(w.word, 40) AS term, 'title' AS source
          FROM matter m CROSS JOIN LATERAL regexp_split_to_table(m.title_search, '[^A-Z0-9]+') AS w(word)
          WHERE length(w.word) >= 2 AND w.word NOT IN ({StopWords})
          UNION ALL
          SELECT m.id, m.client_id, left(regexp_replace(upper(m.matter_number), '[^A-Z0-9]', '', 'g'), 40), 'code' FROM matter m
        ) t WHERE term <> '' GROUP BY matter_id, term, client_id
        """,
        $"""
        INSERT INTO client_search_term (client_id, term)
        SELECT DISTINCT client_id, term FROM (
          SELECT c.id AS client_id, left(w.word, 40) AS term
          FROM client c JOIN person p ON p.id = c.person_id
          CROSS JOIN LATERAL regexp_split_to_table(coalesce(p.name_search, '') || ' ' || coalesce(p.trade_name_search, ''), '[^A-Z0-9]+') AS w(word)
          WHERE length(w.word) >= 2 AND w.word NOT IN ({StopWords})
          UNION ALL
          SELECT c.id, left(regexp_replace(upper(c.code), '[^A-Z0-9]', '', 'g'), 40) FROM client c
        ) t WHERE term <> ''
        """,
    ];

    private static string[] Oracle() =>
    [
        $"""
        INSERT INTO MATTER_SEARCH_TERM (MATTER_ID, TERM, CLIENT_ID, SOURCE)
        SELECT MATTER_ID, TERM, CLIENT_ID, MAX(SOURCE) FROM (
          SELECT m.ID MATTER_ID, m.CLIENT_ID, SUBSTR(REGEXP_SUBSTR(m.TITLE_SEARCH, '[A-Z0-9]+', 1, n.N), 1, 40) TERM, 'title' SOURCE
          FROM MATTER m CROSS JOIN LATERAL (SELECT LEVEL N FROM DUAL CONNECT BY LEVEL <= REGEXP_COUNT(m.TITLE_SEARCH, '[A-Z0-9]+')) n
          WHERE m.TITLE_SEARCH IS NOT NULL
          UNION ALL
          SELECT m.ID, m.CLIENT_ID, SUBSTR(REGEXP_REPLACE(UPPER(m.MATTER_NUMBER), '[^A-Z0-9]', ''), 1, 40), 'code' FROM MATTER m
        ) t
        WHERE TERM IS NOT NULL AND (SOURCE = 'code' OR (LENGTH(TERM) >= 2 AND TERM NOT IN ({StopWords})))
        GROUP BY MATTER_ID, TERM, CLIENT_ID
        """,
        $"""
        INSERT INTO CLIENT_SEARCH_TERM (CLIENT_ID, TERM)
        SELECT DISTINCT CLIENT_ID, TERM FROM (
          SELECT x.ID CLIENT_ID, SUBSTR(REGEXP_SUBSTR(x.T, '[A-Z0-9]+', 1, n.N), 1, 40) TERM, 'name' KIND
          FROM (SELECT c.ID, p.NAME_SEARCH || ' ' || p.TRADE_NAME_SEARCH T FROM CLIENT c JOIN PERSON p ON p.ID = c.PERSON_ID) x
          CROSS JOIN LATERAL (SELECT LEVEL N FROM DUAL CONNECT BY LEVEL <= REGEXP_COUNT(x.T, '[A-Z0-9]+')) n
          UNION ALL
          SELECT c.ID, SUBSTR(REGEXP_REPLACE(UPPER(c.CODE), '[^A-Z0-9]', ''), 1, 40), 'code' FROM CLIENT c
        ) t
        WHERE TERM IS NOT NULL AND (KIND = 'code' OR (LENGTH(TERM) >= 2 AND TERM NOT IN ({StopWords})))
        """,
    ];
}
