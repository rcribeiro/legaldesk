using System.Reflection;
using System.Text.RegularExpressions;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;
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
    public void Holidays_reference_Offices_and_Municipalities_so_Calendar_comes_after_Legal_and_Localities()
    {
        var modules = RegisteredModules().Select(m => Read(m.Module, m.Context)).ToList();
        var calendar = modules.Single(m => m.Module == "calendar");
        Assert.Contains("office", calendar.References); // ADR-0054 §12: firm_holiday.office_id, raw SQL on both providers
        Assert.Contains("municipality", calendar.References); // firm_holiday.municipality_code
        Assert.True(modules.FindIndex(m => m.Module == "legal") < modules.IndexOf(calendar));
        Assert.True(modules.FindIndex(m => m.Module == "localities") < modules.IndexOf(calendar));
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

    /// <summary>
    /// ADR-0051: Legal's columns that reference a Professional get their foreign key from a Time &amp; Expense migration (migrated
    /// after Legal). The columns are the ones Legal's model marks with <c>ReferencesProfessional()</c> (an explicit registry, not
    /// a naming convention); each must have its key on either provider.
    /// </summary>
    [Fact]
    public void Every_Legal_column_that_references_a_Professional_has_its_foreign_key_from_a_later_module()
    {
        var registered = RegisteredModules();
        foreach (var (provider, context) in new (string, Microsoft.EntityFrameworkCore.DbContext)[]
        {
            (PostgreSql, new LegalDesk.Modules.Legal.Infrastructure.LegalDbContextDesignTimeFactory().CreateDbContext([])),
            (Oracle, new LegalDesk.Modules.Legal.Infrastructure.OracleLegalDbContextDesignTimeFactory().CreateDbContext([])),
        })
        {
            using (context)
            {
                var columns = ProfessionalColumns(context.Model);
                Assert.Equal(6, columns.Count); // client.responsible, matter.responsible/requesting/originating/reviewer, matter_reviewer.professional
                var sql = registered.SkipWhile(m => m.Module != "legal").Skip(1).SelectMany(m => Sql(m.Context, provider)).ToList();
                Assert.Empty(MissingProfessionalKeys(columns, sql));
            }
        }
    }

    /// <summary>The columns Legal's model marks as referencing a Professional (lower-cased table and column).</summary>
    private static List<(string Table, string Column)> ProfessionalColumns(Microsoft.EntityFrameworkCore.Metadata.IModel model) =>
        model.GetEntityTypes()
            .SelectMany(e => e.GetProperties()
                .Where(p => (string?)p.FindAnnotation(LegalDesk.Modules.Legal.Infrastructure.ProfessionalReferences.Annotation)?.Value == "professional")
                .Select(p => (e.GetTableName()!.ToLowerInvariant(),
                    p.GetColumnName(Microsoft.EntityFrameworkCore.Metadata.StoreObjectIdentifier.Table(e.GetTableName()!, e.GetSchema()))!.ToLowerInvariant())))
            .ToList();

    [Fact]
    public void A_professional_column_without_its_foreign_key_is_reported()
    {
        (string, string)[] columns = [("matter", "reviewer_professional_id"), ("client", "responsible_professional_id")];
        string[] sql = ["ALTER TABLE CLIENT ADD CONSTRAINT FK_X FOREIGN KEY (RESPONSIBLE_PROFESSIONAL_ID) REFERENCES PROFESSIONAL (ID)"];
        Assert.Equal(["matter.reviewer_professional_id has no foreign key to professional"], MissingProfessionalKeys(columns, sql));
    }

    internal static List<string> MissingProfessionalKeys(IEnumerable<(string Table, string Column)> columns, IEnumerable<string> sql)
    {
        var keyed = sql.SelectMany(s => ProfessionalForeignKey().Matches(s))
            .Select(m => (m.Groups["table"].Value.ToLowerInvariant(), m.Groups["column"].Value.ToLowerInvariant()))
            .ToHashSet();
        return columns.Where(c => !keyed.Contains(c)).Select(c => $"{c.Table}.{c.Column} has no foreign key to professional").Order(StringComparer.Ordinal).ToList();
    }

    private static IEnumerable<string> Sql(Type context, string provider) => Operations(context, provider).OfType<SqlOperation>().Select(o => o.Sql);

    /// <summary>A module's migrations for one provider (the PostgreSQL context, or its Oracle subclass).</summary>
    private static IEnumerable<MigrationOperation> Operations(Type context, string provider) =>
        context.Assembly.GetTypes()
            .Where(t => typeof(Migration).IsAssignableFrom(t) && !t.IsAbstract)
            .Select(t => (Type: t, Context: t.GetCustomAttribute<DbContextAttribute>()?.ContextType))
            .Where(m => m.Context is not null && context.IsAssignableFrom(m.Context) && (m.Context == context) == (provider == PostgreSql))
            .SelectMany(m =>
            {
                var migration = (Migration)Activator.CreateInstance(m.Type)!;
                migration.ActiveProvider = provider;
                return migration.UpOperations;
            });

    [GeneratedRegex("""ALTER\s+TABLE\s+"?(?<table>[A-Za-z_][A-Za-z0-9_]*)"?\s+ADD\s+CONSTRAINT\s+\S+\s+FOREIGN\s+KEY\s*\(\s*"?(?<column>[A-Za-z_][A-Za-z0-9_]*)"?\s*\)\s*REFERENCES\s+"?professional"?\b""", RegexOptions.IgnoreCase)]
    private static partial Regex ProfessionalForeignKey();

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
