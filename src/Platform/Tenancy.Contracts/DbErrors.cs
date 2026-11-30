using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Tenancy.Contracts;

/// <summary>Database errors the application handles the same way on PostgreSQL and Oracle (ADR-0026).</summary>
public static class DbErrors
{
    /// <summary>A unique index refused the save (PostgreSQL 23505, Oracle ORA-00001).</summary>
    public static bool IsUniqueViolation(DbUpdateException error) => error.InnerException switch
    {
        Npgsql.PostgresException pg => pg.SqlState == "23505",
        Oracle.ManagedDataAccess.Client.OracleException ora => ora.Number == 1,
        _ => false,
    };
}
