using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Storage.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The file store in API tests: each Tenant's files in memory, under the same key rules as S3. It can't sign links, so downloads go
/// through the API's one-use link, as on stores without presigning (ADR-0048 §4).
/// </summary>
internal sealed class InMemoryFileStore(ITenantContext tenant) : IFileStore
{
    public static readonly ConcurrentDictionary<string, byte[]> Files = new(StringComparer.Ordinal);

    /// <summary>Upload parts still open (aborted ones are removed): a test checks none is left behind.</summary>
    public static readonly ConcurrentDictionary<string, int> Open = new(StringComparer.Ordinal);

    private string Full(string key) => $"tenants/{tenant.Slug ?? throw new InvalidOperationException("No Tenant.")}/{key}";

    public Task<bool> ExistsAsync(string key, CancellationToken cancellationToken) => Task.FromResult(Files.ContainsKey(Full(key)));

    public async Task PutAsync(string key, Stream content, string contentType, CancellationToken cancellationToken)
    {
        using var copy = new MemoryStream();
        await content.CopyToAsync(copy, cancellationToken);
        Files[Full(key)] = copy.ToArray();
    }

    public Task<Stream> OpenAsync(string key, CancellationToken cancellationToken) =>
        Files.TryGetValue(Full(key), out var bytes) ? Task.FromResult<Stream>(new MemoryStream(bytes)) : throw new FileNotFoundException(key);

    public Task<IFileUpload> OpenWriteAsync(string key, string contentType, CancellationToken cancellationToken)
    {
        Open[Full(key)] = 1;
        return Task.FromResult<IFileUpload>(new Upload(Full(key)));
    }

    public Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        Files.TryRemove(Full(key), out _);
        return Task.CompletedTask;
    }

    public Task<Uri?> GetDownloadLinkAsync(string key, string fileName, TimeSpan lifetime, CancellationToken cancellationToken) => Task.FromResult<Uri?>(null);

    private sealed class Upload(string key) : IFileUpload
    {
        private readonly MemoryStream buffer = new();
        private bool completed;

        public Stream Content => buffer;

        public long Length => buffer.Length;

        public Task CompleteAsync(CancellationToken cancellationToken)
        {
            Files[key] = buffer.ToArray();
            completed = true;
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            Open.TryRemove(key, out _);
            _ = completed;
            buffer.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}

/// <summary>Exports a list as the web does (POST /api/exports, then its download link) and returns the file.</summary>
internal static class ExportClient
{
    public static async Task<byte[]> ExportBytesAsync(this HttpClient api, string list, string query, CancellationToken ct)
    {
        var started = await api.PostAsJsonAsync("/api/exports", new { list, query }, ct);
        var body = await started.Content.ReadAsStringAsync(ct);
        Assert.True(started.StatusCode == HttpStatusCode.Created, $"{started.StatusCode}: {body}");
        var id = (string)JsonNode.Parse(body)!["id"]!;
        var link = await api.PostAsync($"/api/exports/{id}/download", null, ct);
        Assert.Equal(HttpStatusCode.OK, link.StatusCode);
        var url = (string)(await link.Content.ReadFromJsonAsync<JsonObject>(ct))!["url"]!;
        return await api.GetByteArrayAsync(url, ct);
    }

    public static async Task<string> ExportStringAsync(this HttpClient api, string list, string query, CancellationToken ct) =>
        System.Text.Encoding.UTF8.GetString(await api.ExportBytesAsync(list, query, ct)).TrimStart('﻿');

    /// <summary>The words a file is written in for a User who chose no language (pt-BR; docs/specs/exports.md §4.9).</summary>
    public static readonly ListCsvLanguage Default = ListCsvLanguage.For(null);

    /// <summary>A column's header cell as such a file writes it (quoted): <c>H("billable_minutes")</c>.</summary>
    public static string H(string key) => ListCsv.Cell(Default.Header(key));

    /// <summary>Several header cells joined as the file joins them.</summary>
    public static string Headers(params string[] keys) => string.Join(';', keys.Select(H));

    /// <summary>An enum value's cell as such a file writes it (quoted).</summary>
    public static string V(Enum value) => ListCsv.Cell(value, Default);

}
