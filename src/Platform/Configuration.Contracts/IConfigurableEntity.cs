using LegalDesk.Platform.Configuration.Contracts.Expressions;

namespace LegalDesk.Platform.Configuration.Contracts;

/// <summary>
/// A standard entity Tenants can configure (Custom Fields, Layouts). Each business module registers its own,
/// e.g. Legal registers <c>client</c> and <c>matter</c>, with <c>services.AddSingleton&lt;IConfigurableEntity, …&gt;()</c>.
/// </summary>
public interface IConfigurableEntity
{
    /// <summary>Name used in configuration and as the Condition variable, e.g. <c>matter</c>.</summary>
    string Name { get; }

    LocalizedText Label { get; }

    /// <summary>Standard fields a Layout may place and a Condition may read (Custom Fields come from configuration).</summary>
    IReadOnlyList<ExpressionField> StandardFields { get; }
}

/// <summary>The published configuration of the current Tenant, for the modules that render or enforce it.</summary>
public interface IConfigurationReader
{
    /// <summary>The published version, or version 0 with an empty document if nothing was published yet. Cached briefly.</summary>
    Task<PublishedConfiguration> GetPublishedAsync(CancellationToken cancellationToken);
}

public sealed record PublishedConfiguration(int Version, ConfigurationDocument Document);
