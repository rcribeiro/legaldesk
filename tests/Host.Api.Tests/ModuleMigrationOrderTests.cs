using System.Text.RegularExpressions;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// ADR-0031 §3: a module's cross-module foreign key (raw SQL in its migrations) may only reference a table of a module that
/// is migrated before it. Tenant schemas are migrated in registration order (ModuleRegistration), so the order is checked
/// here, on the PostgreSQL and the Oracle migrations alike.
/// </summary>
public sealed partial class ModuleMigrationOrderTests(DatabaseFixture database)
{
    [Fact]
    public async Task Cross_module_foreign_keys_reference_modules_migrated_earlier()
    {
        await using var factory = new ApiFactory(database);
        var migrators = factory.Services.GetServices<ITenantSchemaMigrator>().ToList();
        var owner = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var references = new List<(int Module, string Table, string Migration)>();
        for (var i = 0; i < migrators.Count; i++)
        {
            foreach (var context in DesignTimeContexts(migrators[i].ContextType))
            {
                using (context)
                {
                    foreach (var table in context.Model.GetEntityTypes().Select(e => e.GetTableName()).OfType<string>())
                    {
                        owner.TryAdd(table, i);
                    }

                    foreach (var (id, type) in context.GetService<IMigrationsAssembly>().Migrations)
                    {
                        var migration = (Migration)Activator.CreateInstance(type.AsType())!;
                        migration.ActiveProvider = context.Database.ProviderName!;
                        foreach (var sql in migration.UpOperations.OfType<SqlOperation>())
                        {
                            references.AddRange(ReferencesPattern().Matches(sql.Sql).Select(m => (i, m.Groups[1].Value, id)));
                        }
                    }
                }
            }
        }

        var late = references.Where(r => owner.TryGetValue(r.Table, out var module) && module > r.Module)
            .Select(r => $"{migrators[r.Module].Module} ({r.Migration}) references {r.Table} of {migrators[owner[r.Table]].Module}, which is migrated later")
            .ToList();
        Assert.Empty(late);
        // Not vacuous: Time & Expense's Professionals reference Legal's Persons (ADR-0033), on both providers.
        Assert.Equal(2, references.Count(r => migrators[r.Module].Module == "time_expense" && r.Table.Equals("person", StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>The module's PostgreSQL and Oracle contexts, from its design-time factories (no database connection).</summary>
    private static IEnumerable<DbContext> DesignTimeContexts(Type contextType) =>
        contextType.Assembly.GetTypes()
            .Where(t => !t.IsAbstract && t.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IDesignTimeDbContextFactory<>)
                && contextType.IsAssignableFrom(i.GetGenericArguments()[0])))
            .Select(t => (DbContext)t.GetMethod(nameof(IDesignTimeDbContextFactory<DbContext>.CreateDbContext))!.Invoke(Activator.CreateInstance(t), [Array.Empty<string>()])!);

    [GeneratedRegex(@"REFERENCES\s+""?(\w+)""?", RegexOptions.IgnoreCase)]
    private static partial Regex ReferencesPattern();
}
