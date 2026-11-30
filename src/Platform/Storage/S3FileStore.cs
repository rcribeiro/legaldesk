using System.Net;
using Amazon.S3;
using Amazon.S3.Model;
using LegalDesk.Platform.Storage.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;

namespace LegalDesk.Platform.Storage;

/// <summary>Stores the current Tenant's files under <c>tenants/{slug}/</c> in one bucket.</summary>
internal sealed class S3FileStore(IAmazonS3 s3, StorageOptions options, ITenantContext tenant, TimeProvider clock) : IFileStore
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

    public Task<IFileUpload> OpenWriteAsync(string key, string contentType, CancellationToken cancellationToken) =>
        Task.FromResult<IFileUpload>(new S3Upload(s3, Bucket, FullKey(key), contentType));

    public async Task DeleteAsync(string key, CancellationToken cancellationToken) =>
        await s3.DeleteObjectAsync(Bucket, FullKey(key), cancellationToken);

    public async Task<Uri?> GetDownloadLinkAsync(string key, string fileName, TimeSpan lifetime, CancellationToken cancellationToken)
    {
        if (!options.SignsDownloads)
        {
            return null;
        }

        var request = new GetPreSignedUrlRequest
        {
            BucketName = Bucket,
            Key = FullKey(key),
            Verb = HttpVerb.GET,
            Expires = clock.GetUtcNow().UtcDateTime.Add(lifetime),
            Protocol = options.ServiceUrl?.StartsWith("http://", StringComparison.OrdinalIgnoreCase) == true ? Protocol.HTTP : Protocol.HTTPS,
        };
        request.ResponseHeaderOverrides.ContentDisposition = Attachment(fileName);
        return new Uri(await s3.GetPreSignedURLAsync(request));
    }

    /// <summary>An attachment header for a file name of letters, digits, dots and dashes (Exports name their files so).</summary>
    internal static string Attachment(string fileName) =>
        $"attachment; filename=\"{new string(fileName.Select(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '_').ToArray())}\"";

    /// <summary>
    /// A multipart upload: bytes gather in one 8 MB buffer, sent as a part when full. A file that never filled a part is sent with a
    /// single put on completion (the inline Exports' case: no multipart at all).
    /// </summary>
    private sealed class S3Upload(IAmazonS3 s3, string bucket, string key, string contentType) : Stream, IFileUpload
    {
        public const int PartSize = 8 * 1024 * 1024;

        private readonly MemoryStream buffer = new();
        private readonly List<PartETag> parts = [];
        private string? uploadId;
        private bool completed;
        private long length;

        public Stream Content => this;

        public override long Length => length;

        long IFileUpload.Length => length;

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;

        public override long Position { get => length; set => throw new NotSupportedException(); }

        public override void Write(byte[] array, int offset, int count) => WriteAsync(array, offset, count).GetAwaiter().GetResult();

        public override Task WriteAsync(byte[] array, int offset, int count, CancellationToken cancellationToken) =>
            WriteAsync(array.AsMemory(offset, count), cancellationToken).AsTask();

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> source, CancellationToken cancellationToken = default)
        {
            while (source.Length > 0)
            {
                var take = (int)Math.Min(source.Length, PartSize - buffer.Length);
                buffer.Write(source.Span[..take]);
                source = source[take..];
                length += take;
                if (buffer.Length == PartSize)
                {
                    await SendPartAsync(cancellationToken);
                }
            }
        }

        public override void Flush()
        {
        }

        public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public override int Read(byte[] array, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public async Task CompleteAsync(CancellationToken cancellationToken)
        {
            if (uploadId is null)
            {
                buffer.Position = 0;
                await s3.PutObjectAsync(new PutObjectRequest { BucketName = bucket, Key = key, InputStream = buffer, ContentType = contentType, AutoCloseStream = false }, cancellationToken);
            }
            else
            {
                if (buffer.Length > 0)
                {
                    await SendPartAsync(cancellationToken);
                }

                await s3.CompleteMultipartUploadAsync(new CompleteMultipartUploadRequest { BucketName = bucket, Key = key, UploadId = uploadId, PartETags = parts }, cancellationToken);
            }

            completed = true;
        }

        private async Task SendPartAsync(CancellationToken cancellationToken)
        {
            uploadId ??= (await s3.InitiateMultipartUploadAsync(new InitiateMultipartUploadRequest { BucketName = bucket, Key = key, ContentType = contentType }, cancellationToken)).UploadId;
            buffer.Position = 0;
            var number = parts.Count + 1;
            var response = await s3.UploadPartAsync(new UploadPartRequest
            {
                BucketName = bucket,
                Key = key,
                UploadId = uploadId,
                PartNumber = number,
                PartSize = buffer.Length,
                InputStream = buffer,
            }, cancellationToken);
            parts.Add(new PartETag(number, response.ETag));
            buffer.SetLength(0);
        }

        public override async ValueTask DisposeAsync()
        {
            if (!completed && uploadId is not null)
            {
                try
                {
                    await s3.AbortMultipartUploadAsync(new AbortMultipartUploadRequest { BucketName = bucket, Key = key, UploadId = uploadId });
                }
                catch (Exception)
                {
                    // Never hide why the write stopped. The bucket's lifecycle rule aborts incomplete uploads after a day
                    // (ADR-0048 §10; to be set in the bucket's infrastructure code).
                }
            }

            await buffer.DisposeAsync();
            await base.DisposeAsync();
        }
    }
}
