using LegalDesk.Modules.TimeExpense;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using OracleIndex = LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle.UnbilledTimeIndexWithBillableTime;
using PgIndex = LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.UnbilledTimeIndexWithBillableTime;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The unbilled-time index rebuild of Billable Time (docs/specs/time-review-by-matter.md §4) is safe to run again: after a build
/// that failed half-way (the new index left invalid, the old one still there, the migration not recorded), the next run ends with
/// the new index valid and the old one gone.
/// </summary>
public sealed class BillableMinutesMigrationTests(DatabaseFixture database)
{
    [Fact]
    public async Task Rerunning_the_index_rebuild_after_a_failed_build_ends_with_one_valid_index()
    {
        const string tenant = "te_index_rerun";
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database) { RealMigrations = true };
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm", ct);
        }

        var oracle = database.Provider == DatabaseProvider.Oracle;
        var (newIndex, oldIndex) = oracle ? (OracleIndex.NewIndex, OracleIndex.OldIndex) : (PgIndex.NewIndex, PgIndex.OldIndex);
        await using (var scope = factory.Services.CreateTenantScope(tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
            var migration = (await db.Database.GetAppliedMigrationsAsync(ct)).Single(m => m.EndsWith("_UnbilledTimeIndexWithBillableTime", StringComparison.Ordinal));

            // The failed build: the new index is unusable, the old one still exists, and the migration is not recorded.
            if (oracle)
            {
                await RunAsync(db, $"ALTER INDEX {newIndex} UNUSABLE", ct);
                await RunAsync(db, $"CREATE INDEX {oldIndex} ON TIME_ENTRY (BILLING_STATUS, BILLABLE, ON_PRE_BILL, MATTER_ID, DURATION_MINUTES)", ct);
            }
            else
            {
                await RunAsync(db, $"UPDATE pg_index SET indisvalid = false WHERE indexrelid = '{newIndex}'::regclass", ct);
                await RunAsync(db, $"CREATE INDEX {oldIndex} ON time_entry (billing_status, billable, on_pre_bill, matter_id, duration_minutes)", ct);
            }

            Assert.Equal((0, 1), (await CountAsync(db, newIndex, valid: true, ct), await CountAsync(db, oldIndex, valid: false, ct)));
            var delete = db.GetService<IHistoryRepository>().GetDeleteScript(migration).Trim().TrimEnd(';');
            await db.Database.ExecuteSqlRawAsync(delete, ct);
        }

        var migrator = factory.Services.GetServices<ITenantSchemaMigrator>().Single(m => m.Module == TimeExpenseModule.Name);
        await migrator.MigrateAsync(TenantSchema.ForSlug(tenant), ct);

        await using (var scope = factory.Services.CreateTenantScope(tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
            Assert.Equal((1, 0), (await CountAsync(db, newIndex, valid: true, ct), await CountAsync(db, oldIndex, valid: false, ct)));
            Assert.Contains((await db.Database.GetAppliedMigrationsAsync(ct)), m => m.EndsWith("_UnbilledTimeIndexWithBillableTime", StringComparison.Ordinal));
        }
    }

    /// <summary>Runs DDL built from this test's own constants (index names), never from input.</summary>
    private static Task<int> RunAsync(TimeExpenseDbContext db, string sql, CancellationToken ct) => db.Database.ExecuteSqlRawAsync(sql, ct);

    /// <summary>Indexes of the Tenant's schema with this name; only the valid ones when <paramref name="valid"/>.</summary>
    private static async Task<int> CountAsync(TimeExpenseDbContext db, string name, bool valid, CancellationToken ct) =>
        await db.Database.SqlQueryRaw<int>(db.Database.ProviderName!.Contains("Oracle", StringComparison.Ordinal)
            ? $"SELECT CAST(COUNT(*) AS NUMBER(10)) AS \"Value\" FROM ALL_INDEXES WHERE OWNER = SYS_CONTEXT('USERENV', 'CURRENT_SCHEMA') AND INDEX_NAME = '{name}'"
              + (valid ? " AND STATUS = 'VALID'" : "")
            : "SELECT CAST(COUNT(*) AS integer) AS \"Value\" FROM pg_index i JOIN pg_class c ON c.oid = i.indexrelid JOIN pg_namespace n ON n.oid = c.relnamespace"
              + $" WHERE c.relname = '{name}' AND n.nspname = current_schema()" + (valid ? " AND i.indisvalid" : "")).SingleAsync(ct);
}
