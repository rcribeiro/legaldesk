namespace LegalDesk.Platform.Storage.Contracts;

/// <summary>
/// The current Tenant's files in object storage (ADR-0012). Keys are relative to the Tenant: the store adds the Tenant
/// prefix, so one Tenant can never reach another's files.
/// </summary>
public interface IFileStore
{
    Task<bool> ExistsAsync(string key, CancellationToken cancellationToken);

    /// <summary>Writes (or replaces) the file at <paramref name="key"/>.</summary>
    Task PutAsync(string key, Stream content, string contentType, CancellationToken cancellationToken);

    /// <summary>Opens the file for reading. Throws <see cref="FileNotFoundException"/> when it does not exist.</summary>
    Task<Stream> OpenAsync(string key, CancellationToken cancellationToken);

    /// <summary>
    /// Starts writing a file of any size in parts (an S3 multipart upload of 8 MB parts, ADR-0048 §5), so memory stays at one part
    /// whatever the size. Nothing is visible at <paramref name="key"/> until <see cref="IFileUpload.CompleteAsync"/>; disposing an
    /// upload that wasn't completed aborts it and leaves no file.
    /// </summary>
    Task<IFileUpload> OpenWriteAsync(string key, string contentType, CancellationToken cancellationToken);

    /// <summary>Deletes the file; nothing happens when it doesn't exist.</summary>
    Task DeleteAsync(string key, CancellationToken cancellationToken);

    /// <summary>
    /// A link that downloads the file straight from the store for <paramref name="lifetime"/>, saved as <paramref name="fileName"/>
    /// (an S3 presigned GET with <c>Content-Disposition: attachment</c>). Null when this store can't sign links; the caller then
    /// streams the file itself (ADR-0048 §4).
    /// </summary>
    Task<Uri?> GetDownloadLinkAsync(string key, string fileName, TimeSpan lifetime, CancellationToken cancellationToken);
}

/// <summary>A file being written in parts. Write to <see cref="Content"/>, then <see cref="CompleteAsync"/>.</summary>
public interface IFileUpload : IAsyncDisposable
{
    /// <summary>A write-only stream; it sends a part each time it holds 8 MB.</summary>
    Stream Content { get; }

    /// <summary>Bytes written so far.</summary>
    long Length { get; }

    /// <summary>Sends the last part and makes the file visible.</summary>
    Task CompleteAsync(CancellationToken cancellationToken);
}
