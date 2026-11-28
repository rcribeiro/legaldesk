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
}
