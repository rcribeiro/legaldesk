using System.Collections.Concurrent;
using System.Data.Common;
using System.Diagnostics;
using System.Text;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Oracle.ManagedDataAccess.Client;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Test-only provisioning that costs a fraction of running every module's EF migrations for each test's Tenant, with the same
/// result. Per test process and module, the real migrations run once, through EF exactly as <c>TenantSchemaMigrator</c> runs
/// them, into a template schema that is never a Tenant; every statement they send is recorded. A Tenant schema the module has
/// never migrated then gets those statements replayed, in the same order and transactions, with the template schema's name
/// replaced by the Tenant's: the same tables, constraints, indexes, reference data (Localities) and migration-history rows (on
/// Oracle in PL/SQL blocks, with tables filled by data statements loaded from the template: <see cref="OracleReplay"/>). A
/// schema the module already migrated (a test that migrates down and up again) goes to the real migrator.
/// <para>
/// Every module records into the same template schema, one per test database and process, migrated in registration order as
/// each provisioning runs the modules one after another: a module's migrations may reference an earlier module's tables (a cross-module
/// foreign key, ADR-0031). The name carries a random token, so a template left by an earlier run never meets this one.
/// <c>ReplayedMigrationsTests</c> compares a replayed schema with a migrated one on both databases; tests of migrations
/// themselves (<c>TenantProvisioningTests</c>, migration up/down tests) use <see cref="ApiFactory.RealMigrations"/>.
/// </para>
/// </summary>
internal sealed class ReplayedTenantSchemaMigrator(ITenantSchemaMigrator real, TenantDatabase database, TimeSpan commandTimeout) : ITenantSchemaMigrator
{
    // Per process (one test database per test assembly): the module's recorded statements, keyed by database, provider and context.
    private static readonly ConcurrentDictionary<string, Lazy<Task<Recording>>> Recordings = new(StringComparer.Ordinal);

    // Per process and test database: the one template schema every module records into.
    private static readonly ConcurrentDictionary<string, string> Templates = new(StringComparer.Ordinal);

    public string Module => real.Module;

    public Type ContextType => real.ContextType;

    public Task AfterAllModulesAsync(string schemaName, CancellationToken cancellationToken) => real.AfterAllModulesAsync(schemaName, cancellationToken);

    public async Task MigrateAsync(string schemaName, CancellationToken cancellationToken)
    {
        var recording = await Recordings.GetOrAdd(
            $"{database.Provider}|{database.ConnectionString}|{ContextType.FullName}",
            _ => new Lazy<Task<Recording>>(() => RecordAsync(CancellationToken.None))).Value;
        if (await HistoryExistsAsync(schemaName, cancellationToken))
        {
            await real.MigrateAsync(schemaName, cancellationToken);
            return;
        }

        await ReplayAsync(recording, schemaName, cancellationToken);
    }

    /// <summary>Runs the module's real migrations into the shared template schema, recording every statement EF sends.</summary>
    private async Task<Recording> RecordAsync(CancellationToken cancellationToken)
    {
        var template = Templates.GetOrAdd(
            $"{database.Provider}|{database.ConnectionString}",
            _ => $"{TenantSchema.Prefix}zz_template_{Guid.NewGuid():N}"[..(TenantSchema.Prefix.Length + 24)]);

        // The template already holds the modules before this one: each provisioning migrates the modules one after another, in
        // registration order, so this module's recording starts only once a provisioning finished the module before it, whose
        // recording it awaited. This module's migrations see what they would in a Tenant schema. The first module creates the
        // schema, as provisioning does.
        await CreateSchemaAsync(template, cancellationToken);
        var recorder = new StatementRecorder();
        var started = Stopwatch.GetTimestamp();
        await using (var context = CreateContext(template, recorder))
        {
            context.Database.SetCommandTimeout(commandTimeout);
            await context.Database.MigrateAsync(cancellationToken);
        }

        var took = Stopwatch.GetElapsedTime(started);
        var data = new OracleReplay.DataPlan([], [], "");
        if (database.Provider == DatabaseProvider.Oracle)
        {
            // Before the next module records: the rows this module's migrations left in its tables.
            await using var connection = (OracleConnection)await OpenAsync(schemaName: null, cancellationToken);
            data = await OracleReplay.SnapshotsAsync(
                connection, TenantDbContextExtensions.SchemaName(database.Provider, template), [.. recorder.Statements.Select(s => s.Sql)], cancellationToken);
        }

        var recording = new Recording(template, recorder.Statements, data);
        ReplayProfile.Write(database.Provider, Module, recorder.Statements.Select(s => (s.Sql, s.Took)), took, data);
        return recording;
    }

    private async Task ReplayAsync(Recording recording, string schemaName, CancellationToken cancellationToken)
    {
        var oracle = database.Provider == DatabaseProvider.Oracle;
        var from = TenantDbContextExtensions.SchemaName(database.Provider, recording.Template);
        var to = TenantDbContextExtensions.SchemaName(database.Provider, schemaName);
        await using var connection = await OpenAsync(schemaName, cancellationToken);
        if (oracle)
        {
            try
            {
                await ReplayOracleAsync((OracleConnection)connection, recording, from, to, cancellationToken);
            }
            finally
            {
                await ResetOracleSchemaAsync(connection);
            }

            return;
        }

        var i = 0;
        while (i < recording.Statements.Count)
        {
            // The statements EF ran in one transaction run in one transaction again, transaction by transaction as EF ran them;
            // the rest one by one.
            var transaction = recording.Statements[i].Transaction;
            var transactional = transaction != 0;
            var j = i;
            while (j < recording.Statements.Count && transactional && recording.Statements[j].Transaction == transaction)
            {
                j++;
            }

            if (j == i)
            {
                j = i + 1;
            }

            var batch = recording.Statements.Skip(i).Take(j - i).Select(s => s.Sql.Replace(from, to, StringComparison.Ordinal)).ToList();
            await using var replayTransaction = transactional ? await connection.BeginTransactionAsync(cancellationToken) : null;
            await ExecutePostgresAsync((NpgsqlConnection)connection, (NpgsqlTransaction?)replayTransaction, batch, cancellationToken);
            if (replayTransaction is not null)
            {
                await replayTransaction.CommitAsync(cancellationToken);
            }

            i = j;
        }
    }

    private async Task ExecutePostgresAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, List<string> statements, CancellationToken cancellationToken)
    {
        // One round trip for the whole batch; Npgsql splits the text into its statements as it does for one EF command
        // (which may itself hold several). A statement may end in a comment, so its terminator goes on a line of its own.
        var text = new StringBuilder();
        foreach (var sql in statements)
        {
            var trimmed = sql.TrimEnd();
            text.Append(trimmed).Append(trimmed.EndsWith(';') ? "\n" : "\n;\n");
        }

        await using var batch = new NpgsqlCommand(text.ToString(), connection, transaction) { CommandTimeout = (int)commandTimeout.TotalSeconds };
        await batch.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>
    /// The recorded statements in order, in PL/SQL blocks of a few hundred (one round trip each; Oracle commits each DDL by
    /// itself, as it did when replay sent them one by one), then the rows of the tables loaded from the template.
    /// </summary>
    private async Task ReplayOracleAsync(OracleConnection connection, Recording recording, string from, string to, CancellationToken cancellationToken)
    {
        var statements = recording.Statements
            .Where((_, i) => !recording.Data.Left.Contains(i))
            .Select(s => s.Sql.Replace(from, to, StringComparison.Ordinal))
            .ToList();
        foreach (var (block, first, count) in OracleReplay.Blocks(statements))
        {
            await using var command = connection.CreateCommand();
            command.CommandText = block;
            command.CommandTimeout = (int)commandTimeout.TotalSeconds;
            try
            {
                await command.ExecuteNonQueryAsync(cancellationToken);
            }
            catch (OracleException e) when (OracleReplay.FailedStatement(e) is { } failed && failed >= 1 && failed <= count)
            {
                var sql = statements[first + failed - 1];
                throw new InvalidOperationException(
                    $"Replaying module {Module} into {to} failed on statement {first + failed} of {statements.Count}: {e.Message}\n{sql[..Math.Min(sql.Length, 2000)]}", e);
            }
        }

        foreach (var snapshot in recording.Data.Snapshots)
        {
            await OracleReplay.InsertAsync(connection, snapshot, (int)commandTimeout.TotalSeconds, cancellationToken);
        }
    }

    private async Task<bool> HistoryExistsAsync(string schemaName, CancellationToken cancellationToken)
    {
        var oracle = database.Provider == DatabaseProvider.Oracle;
        var table = $"__ef_migrations_{Module}";
        await using var connection = await OpenAsync(schemaName: null, cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = oracle
            ? "SELECT COUNT(*) FROM all_tables WHERE owner = :owner AND table_name = :name"
            : "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = @owner AND table_name = @name";
        AddParameter(command, "owner", TenantDbContextExtensions.SchemaName(database.Provider, schemaName));
        AddParameter(command, "name", oracle ? table.ToUpperInvariant() : table);
        return Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture) > 0;
    }

    private async Task CreateSchemaAsync(string schemaName, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(schemaName: null, cancellationToken);
        await using var command = connection.CreateCommand();
        // Test-only constant-shaped name ([a-z0-9_]).
        command.CommandText = database.Provider == DatabaseProvider.Oracle
            ? $"""
              BEGIN
                EXECUTE IMMEDIATE 'CREATE USER {schemaName.ToUpperInvariant()} NO AUTHENTICATION QUOTA UNLIMITED ON USERS';
              EXCEPTION WHEN OTHERS THEN
                IF SQLCODE != -1920 THEN RAISE; END IF;
              END;
              """
            : $"CREATE SCHEMA IF NOT EXISTS \"{schemaName}\"";
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>A connection on the schema (search_path / CURRENT_SCHEMA), or on none.</summary>
    private async Task<DbConnection> OpenAsync(string? schemaName, CancellationToken cancellationToken)
    {
        if (database.Provider == DatabaseProvider.Oracle)
        {
            var oracle = new OracleConnection(database.ConnectionString);
            await oracle.OpenAsync(cancellationToken);
            if (schemaName is not null)
            {
                await using var command = oracle.CreateCommand();
                command.CommandText = $"ALTER SESSION SET CURRENT_SCHEMA = {schemaName.ToUpperInvariant()}";
                await command.ExecuteNonQueryAsync(cancellationToken);
            }

            return oracle;
        }

        var postgres = await database.Postgres.OpenConnectionAsync(cancellationToken);
        if (schemaName is not null)
        {
            await using var command = new NpgsqlCommand("SELECT set_config('search_path', $1, false)", postgres);
            command.Parameters.Add(new NpgsqlParameter { Value = schemaName });
            await command.ExecuteScalarAsync(cancellationToken);
        }

        return postgres; // Npgsql resets the session (search_path included) when it goes back to the pool
    }

    // ODP.NET keeps session state in the pool: put the session back on its own schema.
    private static async Task ResetOracleSchemaAsync(DbConnection connection)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "BEGIN EXECUTE IMMEDIATE 'ALTER SESSION SET CURRENT_SCHEMA = ' || SYS_CONTEXT('USERENV', 'SESSION_USER'); END;";
        await command.ExecuteNonQueryAsync();
    }

    private static void AddParameter(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    private DbContext CreateContext(string schemaName, StatementRecorder? interceptor)
    {
        var oracle = database.Provider == DatabaseProvider.Oracle;
        var type = oracle
            ? ContextType.Assembly.GetTypes().Single(t => t.BaseType == ContextType && t.Name == "Oracle" + ContextType.Name)
            : ContextType;
        var options = new DbContextOptionsBuilder((DbContextOptions)Activator.CreateInstance(typeof(DbContextOptions<>).MakeGenericType(type))!);
        options.UseTenantSchema(database, schemaName, Module);
        if (interceptor is not null)
        {
            options.AddInterceptors(interceptor);
        }

        return (DbContext)Activator.CreateInstance(type, options.Options)!;
    }

    private sealed record Recording(string Template, IReadOnlyList<Statement> Statements, OracleReplay.DataPlan Data);

    /// <summary>A recorded statement; <c>Transaction</c> numbers the EF transaction it ran in (from 1), 0 for none.</summary>
    private sealed record Statement(string Sql, int Transaction, TimeSpan Took);

    /// <summary>
    /// Records the statements that change the schema: what EF runs with ExecuteNonQuery (the migrations' commands, the history
    /// table and its rows). Its reads (does the history table exist, which migrations ran) and the schema-setting statement
    /// of the connection interceptors are not replayed: a fresh schema has no history, and replay sets the schema itself.
    /// </summary>
    private sealed class StatementRecorder : DbCommandInterceptor
    {
        private DbTransaction? lastTransaction;
        private int transactions;

        public List<Statement> Statements { get; } = [];

        public override ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData eventData, int result, CancellationToken cancellationToken = default)
        {
            Record(command, eventData.Duration);
            return ValueTask.FromResult(result);
        }

        public override int NonQueryExecuted(DbCommand command, CommandExecutedEventData eventData, int result)
        {
            Record(command, eventData.Duration);
            return result;
        }

        /// <summary>Statements with parameters: EF's migration lock, never a migration's own command (those are literal SQL).</summary>
        public List<string> Skipped { get; } = [];

        private void Record(DbCommand command, TimeSpan took)
        {
            if (command.Parameters.Count > 0)
            {
                Skipped.Add(command.CommandText);
                return;
            }

            // A new transaction object is a new transaction: replay keeps the boundaries EF had.
            if (command.Transaction is { } transaction && !ReferenceEquals(transaction, lastTransaction))
            {
                lastTransaction = transaction;
                transactions++;
            }

            Statements.Add(new Statement(command.CommandText, command.Transaction is null ? 0 : transactions, took));
        }
    }
}

/// <summary>Swaps every module's migrator for <see cref="ReplayedTenantSchemaMigrator"/>.</summary>
internal static class ReplayedTenantMigrations
{
    public static void Use(IServiceCollection services)
    {
        var registrations = services.Where(d => d.ServiceType == typeof(ITenantSchemaMigrator)).ToList();
        foreach (var registration in registrations)
        {
            var index = services.IndexOf(registration);
            services[index] = ServiceDescriptor.Singleton<ITenantSchemaMigrator>(sp =>
            {
                var real = registration.ImplementationFactory is { } factory
                    ? (ITenantSchemaMigrator)factory(sp)
                    : (ITenantSchemaMigrator)(registration.ImplementationInstance ?? ActivatorUtilities.CreateInstance(sp, registration.ImplementationType!));
                var configuration = sp.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>();
                return new ReplayedTenantSchemaMigrator(real, sp.GetRequiredService<TenantDatabase>(), TenantDbContextExtensions.MigrationCommandTimeout(configuration));
            });
        }
    }
}
