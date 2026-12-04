using System.Net;
using System.Text.Json.Nodes;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Walks a keyset list (ADR-0048) page by page through its <c>next</c> cursors.</summary>
internal static class KeysetWalk
{
    /// <summary>
    /// Walks <paramref name="path"/> (with a query string) <paramref name="pageSize"/> rows a page: the same rows, in the same order, as
    /// one page of all of them, none repeated or skipped across ties; returns how many rows there were.
    /// </summary>
    public static async Task<int> AssertAsync(HttpClient api, string path, CancellationToken ct, int pageSize = 2, Func<JsonNode, string>? id = null)
    {
        id ??= i => (string)i["id"]!;
        IEnumerable<string> Ids(JsonObject page) => page["items"]!.AsArray().Select(i => id(i!));
        var whole = await GetAsync(api, $"{path}&pageSize=100", ct);
        Assert.Null(whole["next"]?.GetValue<string>());
        var expected = Ids(whole).ToList();
        Assert.True(expected.Count > pageSize, $"{path}: too few rows to page ({expected.Count})");
        var walked = new List<string>();
        string? next = null;
        do
        {
            var page = await GetAsync(api, $"{path}&pageSize={pageSize}{(next is null ? "" : $"&after={Uri.EscapeDataString(next)}")}", ct);
            walked.AddRange(Ids(page));
            next = page["next"]?.GetValue<string>();
            Assert.True(walked.Count <= expected.Count, path);
        }
        while (next is not null);

        Assert.Equal(expected, walked);
        return expected.Count;
    }

    private static async Task<JsonObject> GetAsync(HttpClient api, string path, CancellationToken ct)
    {
        var response = await api.GetAsync(path, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.IsSuccessStatusCode, $"{path}: {(int)response.StatusCode} {body}");
        return JsonNode.Parse(body)!.AsObject();
    }

    /// <summary>A cursor that isn't one is refused with 400 <c>invalid-cursor</c>: the client starts again from the first page.</summary>
    public static async Task AssertRefusedAsync(HttpClient api, string path, CancellationToken ct)
    {
        var response = await api.GetAsync(path, ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("invalid-cursor", await response.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
    }
}
