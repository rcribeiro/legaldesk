using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Tenancy.Contracts;

/// <summary>Database errors the application handles the same way on PostgreSQL and Oracle (ADR-0026).</summary>
public static partial class DbErrors
{
    /// <summary>A unique index refused the save (PostgreSQL 23505, Oracle ORA-00001).</summary>
    public static bool IsUniqueViolation(DbUpdateException error) => UniqueIndexOf(error) is not null;

    /// <summary>
    /// The unique index or constraint that refused the save, upper case (e.g. <c>IX_MATTER_CODE_KEY</c>), or null when the
    /// error is something else; so a caller maps each index to its own problem instead of every violation to one.
    /// </summary>
    public static string? UniqueIndexOf(DbUpdateException error) => error.InnerException switch
    {
        Npgsql.PostgresException { SqlState: "23505" } pg => (pg.ConstraintName ?? "").ToUpperInvariant(),
        // ORA-00001 itself, or wrapped in ORA-24381 "error(s) in array DML" when EF batches the inserts (Oracle's array binding).
        Oracle.ManagedDataAccess.Client.OracleException ora when ora.Number == 1 || ora.Message.Contains("ORA-00001", StringComparison.Ordinal)
            => OracleUniqueName(ora.Message),
        _ => null,
    };

    /// <summary>
    /// The constraint named in an Oracle message's ORA-00001 line (<c>unique constraint (SCHEMA.NAME) violated</c>), upper case, or ""
    /// when none is named; the search starts at that line, so an earlier parenthesis (ORA-24381's "error(s)") is never taken for it.
    /// </summary>
    public static string OracleUniqueName(string message)
    {
        var at = message.IndexOf("ORA-00001", StringComparison.Ordinal);
        return OracleConstraint().Match(at >= 0 ? message[at..] : message) is { Success: true } m ? m.Groups["name"].Value.ToUpperInvariant() : "";
    }

    /// <summary>
    /// The database broke a lock cycle (PostgreSQL 40P01 deadlock_detected, Oracle ORA-00060): the request can be retried, so
    /// callers answer 409, never 500.
    /// </summary>
    public static bool IsDeadlock(Exception error)
    {
        for (var e = error; e is not null; e = e.InnerException)
        {
            if (e is Npgsql.PostgresException { SqlState: "40P01" } or Oracle.ManagedDataAccess.Client.OracleException { Number: 60 })
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The error is a cancelled command (or its wait), on either database: <see cref="OperationCanceledException"/> (what Npgsql
    /// throws, wrapping PostgreSQL 57014 query_canceled), PostgreSQL 57014 itself, or Oracle ORA-01013 "user requested cancel",
    /// which ODP.NET throws as an <c>OracleException</c>, often under ORA-00604, instead of a cancellation.
    /// </summary>
    public static bool IsCancellation(Exception error)
    {
        for (var e = error; e is not null; e = e.InnerException)
        {
            switch (e)
            {
                case OperationCanceledException:
                case Npgsql.PostgresException { SqlState: "57014" }:
                case Oracle.ManagedDataAccess.Client.OracleException ora when ora.Number == 1013 || ora.Errors.Cast<Oracle.ManagedDataAccess.Client.OracleError>().Any(x => x.Number == 1013)
                    || ora.Message.Contains("ORA-01013", StringComparison.Ordinal):
                    return true;
            }
        }

        return false;
    }

    [GeneratedRegex(@"\((?:[^.()]+\.)?(?<name>[^.()]+)\)", RegexOptions.CultureInvariant)]
    private static partial Regex OracleConstraint();
}
