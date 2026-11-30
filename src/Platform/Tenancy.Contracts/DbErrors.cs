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
        Oracle.ManagedDataAccess.Client.OracleException { Number: 1 } ora => OracleConstraint().Match(ora.Message) is { Success: true } m
            ? m.Groups["name"].Value.ToUpperInvariant()
            : "",
        _ => null,
    };

    [GeneratedRegex(@"\((?:[^.()]+\.)?(?<name>[^.()]+)\)", RegexOptions.CultureInvariant)]
    private static partial Regex OracleConstraint();
}
