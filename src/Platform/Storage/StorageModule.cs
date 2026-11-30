using Amazon.Runtime;
using Amazon.S3;
using LegalDesk.Platform.Storage.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LegalDesk.Platform.Storage;

/// <summary>
/// Registers object storage. Configuration (<c>Storage</c> section): <c>ServiceUrl</c> (empty for AWS S3), <c>Region</c>,
/// <c>Bucket</c>, <c>AccessKey</c> and <c>SecretKey</c> (empty to use the AWS credential chain, e.g. an IAM role), <c>PresignDownloads</c>.
/// </summary>
public static class StorageModule
{
    public const string Name = "storage";

    public static IServiceCollection AddStorageModule(this IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetSection("Storage").Get<StorageOptions>() ?? new StorageOptions();
        services.AddSingleton(options);
        services.AddSingleton<IAmazonS3>(_ =>
        {
            var config = new AmazonS3Config { ForcePathStyle = !string.IsNullOrEmpty(options.ServiceUrl) };
            if (!string.IsNullOrEmpty(options.ServiceUrl))
            {
                config.ServiceURL = options.ServiceUrl;
                config.AuthenticationRegion = options.Region;
            }
            else
            {
                config.RegionEndpoint = Amazon.RegionEndpoint.GetBySystemName(options.Region);
            }

            return string.IsNullOrEmpty(options.AccessKey)
                ? new AmazonS3Client(config)
                : new AmazonS3Client(new BasicAWSCredentials(options.AccessKey, options.SecretKey), config);
        });
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IFileStore, S3FileStore>();
        return services;
    }
}

public sealed class StorageOptions
{
    public string? ServiceUrl { get; set; }
    public string Region { get; set; } = "us-east-1";
    public string? Bucket { get; set; }
    public string? AccessKey { get; set; }
    public string? SecretKey { get; set; }

    /// <summary>
    /// Whether downloads go straight to the store by presigned link (ADR-0048 §4). Default: on for AWS S3 (no
    /// <see cref="ServiceUrl"/>), off for other stores, whose address the browser may not reach (SeaweedFS in compose); the API then
    /// streams the file behind a one-use link.
    /// </summary>
    public bool? PresignDownloads { get; set; }

    public bool SignsDownloads => PresignDownloads ?? string.IsNullOrEmpty(ServiceUrl);
}
