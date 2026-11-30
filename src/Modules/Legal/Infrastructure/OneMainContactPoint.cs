namespace LegalDesk.Modules.Legal.Infrastructure;

/// <summary>
/// The database's guard that a Person has at most one main e-mail, phone and Social Profile among those not archived
/// (integrity, ADR-0003; deferred to the commit, so a save that moves "main" from one row to another passes). The application
/// already enforces it; a violation means another writer changed the Person at the same time.
/// </summary>
internal static class OneMainContactPoint
{
    public static readonly string[] Tables = ["person_email", "person_phone", "person_social_profile"];

    public static string ConstraintName(string table) => $"{table}_one_main";

    /// <summary>True when <paramref name="error"/> (or an inner exception) is this guard refusing a save, on PostgreSQL or Oracle.</summary>
    public static bool Refused(Exception error)
    {
        for (var e = (Exception?)error; e is not null; e = e.InnerException)
        {
            var text = e switch
            {
                Npgsql.PostgresException pg => pg.ConstraintName ?? "",
                Oracle.ManagedDataAccess.Client.OracleException ora => ora.Message,
                _ => "",
            };
            if (text.Contains("_ONE_MAIN", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
