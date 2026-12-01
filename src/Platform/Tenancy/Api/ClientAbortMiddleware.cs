using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace LegalDesk.Platform.Tenancy.Api;

/// <summary>
/// A request the client abandoned (closed tab, navigation, aborted fetch) ends as a cancellation, not as an error, on both
/// databases: Npgsql throws <see cref="OperationCanceledException"/>, but ODP.NET throws ORA-01013 as an <c>OracleException</c>,
/// which the server would otherwise log as an unhandled error and count as a 500. Only when the request's own token is
/// cancelled: the same exceptions in a live request are real errors and go on as before. First in the pipeline.
/// </summary>
public sealed partial class ClientAbortMiddleware(RequestDelegate next, ILogger<ClientAbortMiddleware> logger)
{
    /// <summary>The status recorded for an abandoned request (nginx's "client closed request"); the client never reads it.</summary>
    public const int ClientClosedRequest = 499;

    public async Task InvokeAsync(HttpContext http)
    {
        try
        {
            await next(http);
        }
        catch (Exception e) when (http.RequestAborted.IsCancellationRequested && DbErrors.IsCancellation(e))
        {
            Aborted(logger, http.Request.Method, http.Request.Path);
            if (!http.Response.HasStarted)
            {
                http.Response.StatusCode = ClientClosedRequest;
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "{Method} {Path} was abandoned by the client; its database work was cancelled")]
    private static partial void Aborted(ILogger logger, string method, PathString path);
}
