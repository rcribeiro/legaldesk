using System.Net;
using Amazon.S3;
using Amazon.S3.Model;
using LegalDesk.Platform.Storage.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;

namespace LegalDesk.Platform.Storage;

/// <summary>Stores the current Tenant's files under <c>tenants/{slug}/</c> in one bucket.</summary>
internal sealed class S3FileStore(IAmazonS3 s3, StorageOptions options, ITenantContext tenant) : IFileStore
{
    private string Bucket => options.Bucket is { Length: > 0 } bucket
        ? bucket
        : throw new InvalidOperationException("Object storage is not configured (Storage:Bucket).");

    private string FullKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || key.StartsWith('/') || key.Contains("..", StringComparison.Ordinal))
        {
            throw new ArgumentException($"Invalid file key '{key}'.", nameof(key));
        }

        return $"tenants/{tenant.Slug ?? throw new InvalidOperationException("No Tenant is set for this request or job.")}/{key}";
    }

    public async Task<bool> ExistsAsync(string key, CancellationToken cancellationToken)
    {
        try
        {
            await s3.GetObjectMetadataAsync(Bucket, FullKey(key), cancellationToken);
            return true;
        }
        catch (AmazonS3Exception e) when (e.StatusCode == HttpStatusCode.NotFound)
        {
            return false;
        }
    }

    public async Task PutAsync(string key, Stream content, string contentType, CancellationToken cancellationToken) =>
        await s3.PutObjectAsync(new PutObjectRequest
        {
            BucketName = Bucket,
            Key = FullKey(key),
            InputStream = content,
            ContentType = contentType,
            AutoCloseStream = false,
        }, cancellationToken);

    public async Task<Stream> OpenAsync(string key, CancellationToken cancellationToken)
    {
        try
        {
            var response = await s3.GetObjectAsync(Bucket, FullKey(key), cancellationToken);
            return response.ResponseStream;
        }
        catch (AmazonS3Exception e) when (e.StatusCode == HttpStatusCode.NotFound)
        {
            throw new FileNotFoundException($"File '{key}' was not found.", e);
        }
    }
}
