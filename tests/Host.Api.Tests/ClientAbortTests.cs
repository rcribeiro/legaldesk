using System.Data.Common;
using LegalDesk.Platform.Tenancy.Api;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Oracle.ManagedDataAccess.Client;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// A request the client abandons ends as a cancellation, not an error, on both databases (ClientAbortMiddleware): ODP.NET
/// reports a cancelled command as ORA-01013 (an OracleException), Npgsql as an OperationCanceledException.
/// </summary>
public sealed class ClientAbortTests(DatabaseFixture database)
{
    [Fact]
    public async Task A_cancelled_query_is_recognised_as_a_cancellation_on_this_database()
    {
        var error = await CancelledQueryErrorAsync();
        Assert.True(DbErrors.IsCancellation(error), $"{error.GetType().Name}: {error.Message}");
        Assert.False(DbErrors.IsCancellation(await FailedQueryErrorAsync()));
    }

    [Fact]
    public async Task An_abandoned_request_whose_query_was_cancelled_ends_quietly_with_499()
    {
        var cancelled = await CancelledQueryErrorAsync();
        using var aborted = new CancellationTokenSource();
        await aborted.CancelAsync();
        var http = new DefaultHttpContext { RequestAborted = aborted.Token };

        await new ClientAbortMiddleware(_ => Task.FromException(cancelled), NullLogger<ClientAbortMiddleware>.Instance).InvokeAsync(http);

        Assert.Equal(ClientAbortMiddleware.ClientClosedRequest, http.Response.StatusCode);
    }

    [Fact]
    public async Task Errors_of_live_requests_and_real_database_errors_still_propagate()
    {
        var cancelled = await CancelledQueryErrorAsync();
        var live = new DefaultHttpContext();
        var thrown = await Assert.ThrowsAnyAsync<Exception>(() =>
            new ClientAbortMiddleware(_ => Task.FromException(cancelled), NullLogger<ClientAbortMiddleware>.Instance).InvokeAsync(live));
        Assert.Same(cancelled, thrown);

        // Abandoned, but the query failed for its own reason: still an error.
        var failed = await FailedQueryErrorAsync();
        using var aborted = new CancellationTokenSource();
        await aborted.CancelAsync();
        var gone = new DefaultHttpContext { RequestAborted = aborted.Token };
        Assert.Same(failed, await Assert.ThrowsAnyAsync<DbException>(() =>
            new ClientAbortMiddleware(_ => Task.FromException(failed), NullLogger<ClientAbortMiddleware>.Instance).InvokeAsync(gone)));
    }

    /// <summary>What the driver throws when a running query's token is cancelled (a 10-second sleep, cancelled after 300 ms).</summary>
    private async Task<Exception> CancelledQueryErrorAsync()
    {
        await using var connection = await OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = database.Provider == DatabaseProvider.Oracle ? "BEGIN DBMS_SESSION.SLEEP(10); END;" : "SELECT pg_sleep(10)";
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        return await Assert.ThrowsAnyAsync<Exception>(() => command.ExecuteNonQueryAsync(cancel.Token));
    }

    private async Task<DbException> FailedQueryErrorAsync()
    {
        await using var connection = await OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT no_such_column FROM no_such_table";
        return await Assert.ThrowsAnyAsync<DbException>(() => command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));
    }

    private async Task<DbConnection> OpenAsync()
    {
        DbConnection connection = database.Provider == DatabaseProvider.Oracle
            ? new OracleConnection(database.ConnectionString)
            : new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        return connection;
    }
}
