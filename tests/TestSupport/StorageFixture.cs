using Amazon.Runtime;
using Amazon.S3;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

namespace LegalDesk.TestSupport;

/// <summary>
/// S3-compatible object storage (SeaweedFS, as in compose.yaml) for tests that store files, e.g. the Legacy Archive's BLOBs.
/// Starts with the legacy tests only (LEGALDESK_TEST_LEGACY=1).
/// </summary>
public sealed class StorageFixture : IAsyncLifetime
{
    public const string Bucket = "legaldesk-test";
    private IContainer? container;

    public string ServiceUrl => $"http://{container!.Hostname}:{container.GetMappedPublicPort(8333)}";

    /// <summary>The <c>Storage</c> settings for <c>AddStorageModule</c>.</summary>
    public IEnumerable<KeyValuePair<string, string?>> Settings =>
    [
        new("Storage:ServiceUrl", ServiceUrl),
        new("Storage:Bucket", Bucket),
        new("Storage:AccessKey", "test"),
        new("Storage:SecretKey", "test"),
    ];

    public AmazonS3Client Client() =>
        new(new BasicAWSCredentials("test", "test"), new AmazonS3Config { ServiceURL = ServiceUrl, ForcePathStyle = true, AuthenticationRegion = "us-east-1" });

    public async ValueTask InitializeAsync()
    {
        if (!LegacyOracleFixture.Enabled)
        {
            return;
        }

        container = new ContainerBuilder("chrislusf/seaweedfs:4.55")
            .WithCommand("server", "-dir=/data", "-s3", "-s3.port=8333", "-ip.bind=0.0.0.0")
            .WithPortBinding(8333, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r => r.ForPort(8333).ForStatusCodeMatching(_ => true)))
            .Build();
        await container.StartAsync();

        // Without an S3 identity file SeaweedFS accepts any credentials; the bucket may take a moment to be creatable.
        using var s3 = Client();
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await s3.PutBucketAsync(Bucket);
                return;
            }
            catch (Exception) when (attempt < 30)
            {
                await Task.Delay(1000);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (container is not null)
        {
            await container.DisposeAsync();
        }
    }
}
