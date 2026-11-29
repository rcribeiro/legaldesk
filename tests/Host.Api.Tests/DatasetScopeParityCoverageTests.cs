using System.Reflection;
using LegalDesk.Platform.Dashboard.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Marks the test that proves a Dataset's row scope equals its module's list endpoint for the same filter (ADR-0040,
/// consequences: "every Dataset has a scope-parity test").
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public sealed class ScopeParityAttribute(string dataset) : Attribute
{
    public string Dataset { get; } = dataset;
}

/// <summary>Fails when a module publishes a Dataset that no <see cref="ScopeParityAttribute"/> test covers.</summary>
public sealed class DatasetScopeParityCoverageTests
{
    [Fact]
    public void Every_registered_Dataset_has_a_scope_parity_test()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = "Host=localhost;Database=scope_parity_test", // never opened
        }).Build();
        var services = new ServiceCollection().AddSingleton<IConfiguration>(configuration);
        services.AddLogging();
        services.AddLegalDeskModules(configuration);
        using var provider = services.BuildServiceProvider();

        var covered = typeof(DatasetScopeParityCoverageTests).Assembly.GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static))
            .SelectMany(m => m.GetCustomAttributes<ScopeParityAttribute>())
            .Select(a => a.Dataset)
            .ToHashSet(StringComparer.Ordinal);
        var missing = provider.GetServices<DatasetRegistration>().Select(d => d.Key).Where(k => !covered.Contains(k)).ToList();
        Assert.Empty(missing);
    }
}
