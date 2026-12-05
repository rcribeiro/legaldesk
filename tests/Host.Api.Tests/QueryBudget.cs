using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Xunit.v3;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The test asserts the query budget <see cref="Key"/> of <c>tests/budgets.json</c>: every request it sends with
/// <see cref="QueryBudgets.MeasuredAsync"/> under that key may run at most that many database commands, and it must send at
/// least one. Budgets only go down (see the file's comment).
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public sealed class QueryBudgetAttribute(string key) : BeforeAfterTestAttribute
{
    public string Key { get; } = key;

    public override void Before(MethodInfo methodUnderTest, IXunitTest test)
    {
        QueryCounter.Start();
        _ = QueryBudgets.Of(Key); // fails early on a key the file doesn't have
    }

    public override void After(MethodInfo methodUnderTest, IXunitTest test) => QueryBudgets.Verify(test.UniqueID, Key);
}

/// <summary>Reads <c>tests/budgets.json</c> and checks the requests a test measured against it.</summary>
public static class QueryBudgets
{
    /// <summary>The Activity tag that marks a measured request's commands (<see cref="QueryCounter"/>).</summary>
    public const string RequestTag = "query.budget";

    private const string Header = "X-Test-Query-Budget";

    private static readonly Lazy<IReadOnlyDictionary<string, int>> Budgets = new(Load);
    private static readonly ConcurrentDictionary<string, ConcurrentQueue<int>> Measured = new(StringComparer.Ordinal);

    public static IReadOnlyDictionary<string, int> All => Budgets.Value;

    public static int Of(string key) =>
        Budgets.Value.TryGetValue(key, out var budget) ? budget : throw new InvalidOperationException($"tests/budgets.json has no query budget '{key}'.");

    /// <summary>Sends <paramref name="request"/> and records how many database commands the API ran for it, under <paramref name="key"/>.</summary>
    public static async Task<HttpResponseMessage> MeasuredAsync(this HttpClient client, string key, HttpRequestMessage request, CancellationToken ct)
    {
        _ = Of(key);
        QueryCounter.Start();
        var id = Guid.NewGuid().ToString("N");
        request.Headers.Add(Header, id);
        var response = await client.SendAsync(request, ct);
        Measured.GetOrAdd($"{TestContext.Current.Test!.UniqueID}|{key}", _ => new ConcurrentQueue<int>()).Enqueue(QueryCounter.OfRequest(id));
        return response;
    }

    /// <summary>
    /// Runs background work (a job, a Pre-bill unit) and records its database commands under <paramref name="key"/>, per
    /// <paramref name="units"/> (rounded up): a budget per 2,000 lines, say, for a run of 50,000.
    /// </summary>
    public static async Task MeasuredWorkAsync(string key, Func<Task> work, int units = 1)
    {
        _ = Of(key);
        QueryCounter.Start();
        var id = Guid.NewGuid().ToString("N");
        using (new Activity("query-budget").SetTag(RequestTag, id).Start())
        {
            await work();
        }

        var count = QueryCounter.OfRequest(id);
        TestContext.Current.TestOutputHelper?.WriteLine($"{key}: {count} commands for {units} unit(s)");
        Measured.GetOrAdd($"{TestContext.Current.Test!.UniqueID}|{key}", _ => new ConcurrentQueue<int>()).Enqueue((count + units - 1) / units);
    }

    /// <summary>
    /// Sends a GET and returns how many database commands the API ran for it, recorded under no budget: for a cost the test bounds
    /// itself (a scan's cost per chunk, multiplied out to its cap).
    /// </summary>
    public static async Task<(HttpResponseMessage Response, int Commands)> CountedGetAsync(this HttpClient client, string path, CancellationToken ct)
    {
        QueryCounter.Start();
        var id = Guid.NewGuid().ToString("N");
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add(Header, id);
        var response = await client.SendAsync(request, ct);
        return (response, QueryCounter.OfRequest(id));
    }

    public static Task<HttpResponseMessage> MeasuredGetAsync(this HttpClient client, string key, string path, CancellationToken ct) =>
        client.MeasuredAsync(key, new HttpRequestMessage(HttpMethod.Get, path), ct);

    internal static void Verify(string testId, string key)
    {
        var budget = Of(key);
        if (!Measured.TryRemove($"{testId}|{key}", out var counts) || counts.IsEmpty)
        {
            throw new InvalidOperationException($"[QueryBudget(\"{key}\")]: the test measured no request (use MeasuredAsync).");
        }

        var worst = counts.Max();
        TestContext.Current.SendDiagnosticMessage($"Query budget '{key}': {worst} of {budget} commands (requests: {string.Join(", ", counts)}).");
        if (worst > budget)
        {
            throw new InvalidOperationException(
                $"Query budget '{key}' exceeded: a request ran {worst} database commands, the budget is {budget} (requests: {string.Join(", ", counts)}).");
        }
    }

    /// <summary>Marks the commands of a request that carries the measuring header (registered by <see cref="ApiFactory"/>).</summary>
    internal sealed class Middleware : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (HttpContext http, RequestDelegate nextMiddleware) =>
            {
                if (!http.Request.Headers.TryGetValue(Header, out var id))
                {
                    await nextMiddleware(http);
                    return;
                }

                using var activity = new Activity("query-budget").SetTag(RequestTag, id.ToString()).Start();
                await nextMiddleware(http);
            });
            next(app);
        };
    }

    private static Dictionary<string, int> Load()
    {
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "budgets.json"));
        using var json = JsonDocument.Parse(file);
        var budgets = json.RootElement.GetProperty("queries").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetInt32(), StringComparer.Ordinal);
        // Oracle's own numbers where its provider runs a different count (one batch per table on a save), keyed the same way.
        if (string.Equals(Environment.GetEnvironmentVariable("LEGALDESK_TEST_DATABASE"), "oracle", StringComparison.OrdinalIgnoreCase)
            && json.RootElement.TryGetProperty("queriesOracle", out var oracle))
        {
            foreach (var p in oracle.EnumerateObject())
            {
                budgets[p.Name] = p.Value.GetInt32();
            }
        }

        return budgets;
    }
}

/// <summary>Every budget in the file is asserted by some test, so a budget nobody checks can't sit there looking enforced.</summary>
public sealed class QueryBudgetCatalogueTests
{
    [Fact]
    public void Every_query_budget_is_asserted_by_a_test()
    {
        var asserted = typeof(QueryBudgetCatalogueTests).Assembly.GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            .SelectMany(m => m.GetCustomAttributes<QueryBudgetAttribute>())
            .Select(a => a.Key)
            .ToHashSet(StringComparer.Ordinal);
        Assert.Equal([], QueryBudgets.All.Keys.Where(k => !asserted.Contains(k)).Order(StringComparer.Ordinal));
    }
}
