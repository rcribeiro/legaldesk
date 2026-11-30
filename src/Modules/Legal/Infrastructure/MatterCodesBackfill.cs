using LegalDesk.Modules.Legal.Domain;

namespace LegalDesk.Modules.Legal.Infrastructure;

/// <summary>
/// Set-based SQL that writes the Matter Code of the Matters already in a Tenant with the default format
/// <c>{client}/{number}</c> (ADR-0049), its key (<see cref="MatterCodeFormat.Key"/>) and its code search term, the same on
/// PostgreSQL and Oracle. Released migrations call it: never change the SQL it returns.
/// </summary>
public static class MatterCodesBackfill
{
    public static string[] Sql(bool oracle) => oracle
        ?
        [
            "UPDATE MATTER m SET CODE = (SELECT c.CODE || '/' || m.MATTER_NUMBER FROM CLIENT c WHERE c.ID = m.CLIENT_ID)",
            $"UPDATE MATTER SET CODE_KEY = TRIM(BOTH '/' FROM REGEXP_REPLACE(UPPER(CODE), '[^A-Z0-9]+', '/')), CODE_FORMAT = '{MatterCodeFormat.Default}'",
            TermsSql(oracle),
        ]
        :
        [
            "UPDATE matter m SET code = c.code || '/' || m.matter_number FROM client c WHERE c.id = m.client_id",
            $"UPDATE matter SET code_key = trim(both '/' from regexp_replace(upper(code), '[^A-Z0-9]+', '/', 'g')), code_format = '{MatterCodeFormat.Default}'",
            TermsSql(oracle),
        ];

    /// <summary>Each Matter's code as one search term without separators, unless the Matter already has that term.</summary>
    public static string TermsSql(bool oracle) => oracle
        ? """
          INSERT INTO MATTER_SEARCH_TERM (MATTER_ID, TERM, CLIENT_ID, SOURCE)
          SELECT t.ID, t.TERM, t.CLIENT_ID, 'code' FROM (SELECT ID, CLIENT_ID, SUBSTR(REGEXP_REPLACE(UPPER(CODE), '[^A-Z0-9]', ''), 1, 40) TERM FROM MATTER) t
          WHERE t.TERM IS NOT NULL AND NOT EXISTS (SELECT 1 FROM MATTER_SEARCH_TERM x WHERE x.MATTER_ID = t.ID AND x.TERM = t.TERM)
          """
        : """
          INSERT INTO matter_search_term (matter_id, term, client_id, source)
          SELECT t.id, t.term, t.client_id, 'code' FROM (SELECT id, client_id, left(regexp_replace(upper(code), '[^A-Z0-9]', '', 'g'), 40) AS term FROM matter) t
          WHERE t.term <> '' AND NOT EXISTS (SELECT 1 FROM matter_search_term x WHERE x.matter_id = t.id AND x.term = t.term)
          """;
}
