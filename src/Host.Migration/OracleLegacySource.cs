using System.Runtime.CompilerServices;
using LegalDesk.Platform.Migration.Contracts;
using Oracle.ManagedDataAccess.Client;

namespace LegalDesk.Host.Migration;

/// <summary>Reads the LegalDesk 12 tables on Oracle. Read-only by intent: run it with a user that only has SELECT.</summary>
public sealed class OracleLegacySource(string connectionString, string schema) : ILegacySource
{
    public string Schema { get; } = schema.ToUpperInvariant();

    public async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryAsync(string sql, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var connection = new OracleConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.FetchSize = 4 * 1024 * 1024;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var names = Enumerable.Range(0, reader.FieldCount).Select(i => reader.GetName(i).ToUpperInvariant()).ToArray();
        while (await reader.ReadAsync(cancellationToken))
        {
            var row = new Dictionary<string, object?>(names.Length, StringComparer.Ordinal);
            for (var i = 0; i < names.Length; i++)
            {
                row[names[i]] = await reader.IsDBNullAsync(i, cancellationToken) ? null : reader.GetValue(i);
            }

            yield return row;
        }
    }
}
