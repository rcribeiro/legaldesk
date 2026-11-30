using LegalDesk.Platform.Storage;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.TestSupport;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The S3 file store's multipart writes and download links (ADR-0048 §4-5) against SeaweedFS, the S3 store of compose. Runs with
/// the storage container (LEGALDESK_TEST_LEGACY=1, CI's Oracle job).
/// </summary>
public sealed class S3FileStoreTests(StorageFixture storage) : IClassFixture<StorageFixture>
{
    [Fact]
    public async Task A_large_file_goes_up_in_parts_and_downloads_by_a_presigned_link_and_an_aborted_one_leaves_nothing()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run the object storage tests (starts SeaweedFS).");
        var ct = TestContext.Current.CancellationToken;
        using var s3 = storage.Client();
        var options = new StorageOptions { ServiceUrl = storage.ServiceUrl, Bucket = StorageFixture.Bucket, PresignDownloads = true };
        var store = new S3FileStore(s3, options, new FixedTenant("s3_store"), TimeProvider.System);

        // 20 MB: two full 8 MB parts and a last one; memory holds one part at a time.
        var row = System.Text.Encoding.UTF8.GetBytes(new string('x', 1023) + "\n");
        await using (var upload = await store.OpenWriteAsync("exports/big.csv", "text/csv", ct))
        {
            for (var i = 0; i < 20 * 1024; i++)
            {
                await upload.Content.WriteAsync(row, ct);
            }

            await upload.CompleteAsync(ct);
            Assert.Equal(20L * 1024 * 1024, upload.Length);
        }

        await using (var read = await store.OpenAsync("exports/big.csv", ct))
        {
            var total = 0L;
            var buffer = new byte[64 * 1024];
            for (int n; (n = await read.ReadAsync(buffer, ct)) > 0;)
            {
                total += n;
            }

            Assert.Equal(20L * 1024 * 1024, total);
        }

        var link = await store.GetDownloadLinkAsync("exports/big.csv", "casos-2026-11-29-1432.csv", TimeSpan.FromMinutes(5), ct);
        using var http = new HttpClient();
        using var response = await http.GetAsync(link, HttpCompletionOption.ResponseHeadersRead, ct);
        Assert.True(response.IsSuccessStatusCode, response.StatusCode.ToString());
        Assert.Contains("casos-2026-11-29-1432.csv", response.Content.Headers.ContentDisposition?.ToString() ?? "", StringComparison.Ordinal);

        await using (var aborted = await store.OpenWriteAsync("exports/aborted.csv", "text/csv", ct))
        {
            for (var i = 0; i < 9 * 1024; i++)
            {
                await aborted.Content.WriteAsync(row, ct); // a part went up; never completed
            }
        }

        Assert.False(await store.ExistsAsync("exports/aborted.csv", ct));
        await store.DeleteAsync("exports/big.csv", ct);
        Assert.False(await store.ExistsAsync("exports/big.csv", ct));
        var unsigned = new StorageOptions { ServiceUrl = storage.ServiceUrl, Bucket = StorageFixture.Bucket }; // not AWS: the API streams instead
        Assert.Null(await new S3FileStore(s3, unsigned, new FixedTenant("s3_store"), TimeProvider.System).GetDownloadLinkAsync("x", "x.csv", TimeSpan.FromMinutes(1), ct));
    }

    private sealed class FixedTenant(string slug) : ITenantContext
    {
        public string? Slug { get; } = slug;
    }
}
