using System.Reflection;
using System.Text.RegularExpressions;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// ADR-0031: a module whose migration references another module's table (a foreign key across modules) must be migrated
/// after it, so <c>ModuleRegistration</c> lists modules in dependency order and <c>TenantProvisioner</c> migrates them in that
/// order. This reads every module's migrations (PostgreSQL and Oracle): the tables each creates, and the tables each
/// references through EF foreign keys or raw SQL <c>REFERENCES</c>.
/// </summary>
public sealed partial class ModuleOrderTests
{
    private const string PostgreSql = "Npgsql.EntityFrameworkCore.PostgreSQL";
    private const string Oracle = "Oracle.EntityFrameworkCore";

    [Fact]
    public void Every_module_is_migrated_after_the_modules_whose_tables_its_migrations_reference()
    {
        var modules = RegisteredModules().Select(m => Read(m.Module, m.Context)).ToList();
        Assert.Empty(Violations(modules));
    }

    [Fact]
    public void Addresses_reference_Municipalities_so_Localities_comes_before_Legal()
    {
        var modules = RegisteredModules().Select(m => Read(m.Module, m.Context)).ToList();
        var legal = modules.Single(m => m.Module == "legal");
        Assert.Contains("municipality", legal.References);
        Assert.Contains("municipality", modules.Single(m => m.Module == "localities").Owns);
        Assert.True(modules.FindIndex(m => m.Module == "localities") < modules.IndexOf(legal));
    }

    [Fact]
    public void Professionals_and_Time_Entries_reference_Legal_so_Legal_comes_before_TimeExpense()
    {
        var modules = RegisteredModules().Select(m => Read(m.Module, m.Context)).ToList();
        var timeExpense = modules.Single(m => m.Module == "time_expense");
        Assert.Contains("person", timeExpense.References); // ADR-0033: professional.person_id, raw SQL on both providers
        Assert.Contains("matter", timeExpense.References); // ADR-0034: time_entry.matter_id, raw SQL on both providers
        Assert.True(modules.FindIndex(m => m.Module == "legal") < modules.IndexOf(timeExpense));
    }

    [Fact]
    public void A_module_registered_before_the_module_it_references_is_reported()
    {
        var localities = new ModuleTables("localities", ["municipality"], []);
        var legal = new ModuleTables("legal", ["person_address", "matter_payor"], ["person_address", "municipality"]);

        Assert.Empty(Violations([localities, legal]));
        Assert.Equal(["legal references municipality, owned by localities, which is migrated later"], Violations([legal, localities]));
        Assert.Equal(["legal references unknown_table, which no module creates"],
            Violations([localities, legal with { References = ["unknown_table"] }]));
    }

    internal sealed record ModuleTables(string Module, IReadOnlyCollection<string> Owns, IReadOnlyCollection<string> References);

    internal static List<string> Violations(IReadOnlyList<ModuleTables> modulesInOrder)
    {
        var owner = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < modulesInOrder.Count; i++)
        {
            foreach (var table in modulesInOrder[i].Owns)
            {
                owner[table] = i;
            }
        }

        var violations = new List<string>();
        for (var i = 0; i < modulesInOrder.Count; i++)
        {
            foreach (var table in modulesInOrder[i].References.Order(StringComparer.Ordinal))
            {
                if (!owner.TryGetValue(table, out var o))
                {
                    violations.Add($"{modulesInOrder[i].Module} references {table}, which no module creates");
                }
                else if (o > i)
                {
                    violations.Add($"{modulesInOrder[i].Module} references {table}, owned by {modulesInOrder[o].Module}, which is migrated later");
                }
            }
        }

        return violations;
    }

    /// <summary>The modules in the order the hosts register, and so migrate, them.</summary>
    private static List<(string Module, Type Context)> RegisteredModules()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = "Host=localhost;Database=module_order_test", // never opened
        }).Build();
        var services = new ServiceCollection().AddSingleton<IConfiguration>(configuration);
        services.AddLogging();
        services.AddLegalDeskModules(configuration);
        using var provider = services.BuildServiceProvider();
        return provider.GetServices<ITenantSchemaMigrator>().Select(m => (m.Module, m.ContextType)).ToList();
    }

    /// <summary>The tables a module's migrations create and reference, on both providers (names lower-cased).</summary>
    private static ModuleTables Read(string module, Type context)
    {
        var owns = new HashSet<string>(StringComparer.Ordinal);
        var references = new HashSet<string>(StringComparer.Ordinal);
        var migrations = context.Assembly.GetTypes()
            .Where(t => typeof(Migration).IsAssignableFrom(t) && !t.IsAbstract)
            .Select(t => (Type: t, Context: t.GetCustomAttribute<DbContextAttribute>()?.ContextType))
            .Where(m => m.Context is not null && context.IsAssignableFrom(m.Context));
        foreach (var (type, migrationContext) in migrations)
        {
            var migration = (Migration)Activator.CreateInstance(type)!;
            migration.ActiveProvider = migrationContext == context ? PostgreSql : Oracle;
            foreach (var operation in migration.UpOperations)
            {
                switch (operation)
                {
                    case CreateTableOperation create:
                        owns.Add(create.Name.ToLowerInvariant());
                        references.UnionWith(create.ForeignKeys.Select(f => f.PrincipalTable.ToLowerInvariant()));
                        break;
                    case RenameTableOperation rename when rename.NewName is not null:
                        owns.Add(rename.NewName.ToLowerInvariant());
                        break;
                    case AddForeignKeyOperation foreignKey:
                        references.Add(foreignKey.PrincipalTable.ToLowerInvariant());
                        break;
                    case SqlOperation sql:
                        references.UnionWith(ReferencesClause().Matches(sql.Sql).Select(m => m.Groups["table"].Value.ToLowerInvariant()));
                        break;
                }
            }
        }

        // Tables a module dropped later stay "owned": a reference to them is still that module's.
        return new ModuleTables(module, owns, references);
    }

    [GeneratedRegex("""\bREFERENCES\s+"?(?<table>[A-Za-z_][A-Za-z0-9_]*)"?""", RegexOptions.IgnoreCase)]
    private static partial Regex ReferencesClause();
}
