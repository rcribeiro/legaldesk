using System.Collections.Concurrent;
using LegalDesk.Platform.Dashboard.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.AspNetCore.TestHost;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Datasets and Widgets that exist only in the Home Dashboard framework tests (docs/specs/home-dashboard.md §11, PR 1): they
/// count their queries per Tenant, and one waits longer than the Widget timeout. Synthetic data only.
/// </summary>
internal static class DashboardFakes
{
    /// <summary>Queries run per Tenant and Dataset ("tenant|dataset").</summary>
    public static readonly ConcurrentDictionary<string, int> Queries = new(StringComparer.Ordinal);

    /// <summary>Queries of the slow Dataset that were cancelled, per Tenant.</summary>
    public static readonly ConcurrentDictionary<string, int> Cancelled = new(StringComparer.Ordinal);

    public static int QueriesOf(string tenant, string dataset) => Queries.GetValueOrDefault($"{tenant}|{dataset}");

    /// <summary>An API whose Widget Catalogue also holds the fake Widgets.</summary>
    public static Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> WithFakes(this ApiFactory factory) =>
        factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
        {
            services.AddDataset<OwnDataset>(OwnDataset.DatasetKey);
            services.AddDataset<EveryoneDataset>(EveryoneDataset.DatasetKey);
            services.AddDataset<SlowDataset>(SlowDataset.DatasetKey);
            services.AddWidget<OwnWidget>();
            services.AddWidget<SharedWidgetA>();
            services.AddWidget<SharedWidgetB>();
            services.AddWidget<EveryoneWidget>();
            services.AddWidget<SlowWidget>();
        }));

    /// <summary>Own-scoped, like Time Entries without view-all: the value is the length of the session User's sign-in.</summary>
    internal sealed class OwnDataset(ITenantContext tenant) : IDataset
    {
        public const string DatasetKey = "test-own";

        public string Key => DatasetKey;
        public IReadOnlyList<string> PermissionsAnyOf => [Permissions.TimeEntriesRecord, Permissions.TimeEntriesViewAll];
        public DatasetFreshness Freshness => DatasetFreshness.Live;
        public IReadOnlyList<DatasetField> Fields => [DatasetField.Measure("value", FieldType.Count, MeasureKind.Sum)];

        public string ScopeKey(AccessSnapshot access) => "own:" + access.Login;

        public Task<DatasetResult> QueryAsync(DatasetQuery query, AccessSnapshot access, CancellationToken cancellationToken)
        {
            Queries.AddOrUpdate($"{tenant.Slug}|{Key}", 1, (_, n) => n + 1);
            return Task.FromResult(new DatasetResult([new([new(access.Login)], [access.Login.Length])], DateTimeOffset.UtcNow));
        }
    }

    /// <summary>Needs time-entries.view-all: everyone's rows.</summary>
    internal sealed class EveryoneDataset(ITenantContext tenant) : IDataset
    {
        public const string DatasetKey = "test-everyone";

        public string Key => DatasetKey;
        public IReadOnlyList<string> PermissionsAnyOf => [Permissions.TimeEntriesViewAll];
        public DatasetFreshness Freshness => DatasetFreshness.Live;
        public IReadOnlyList<DatasetField> Fields => [DatasetField.Measure("value", FieldType.Count, MeasureKind.Sum)];

        public string ScopeKey(AccessSnapshot access) => "all";

        public Task<DatasetResult> QueryAsync(DatasetQuery query, AccessSnapshot access, CancellationToken cancellationToken)
        {
            Queries.AddOrUpdate($"{tenant.Slug}|{Key}", 1, (_, n) => n + 1);
            return Task.FromResult(new DatasetResult([new([new("all")], [42])], DateTimeOffset.UtcNow));
        }
    }

    /// <summary>Waits 4 seconds, past the 3-second Widget timeout (Example 20).</summary>
    internal sealed class SlowDataset(ITenantContext tenant) : IDataset
    {
        public const string DatasetKey = "test-slow";

        public string Key => DatasetKey;
        public IReadOnlyList<string> PermissionsAnyOf => [Permissions.TimeEntriesRecord];
        public DatasetFreshness Freshness => DatasetFreshness.Live;
        public IReadOnlyList<DatasetField> Fields => [];

        public string ScopeKey(AccessSnapshot access) => "own:" + access.Login;

        public async Task<DatasetResult> QueryAsync(DatasetQuery query, AccessSnapshot access, CancellationToken cancellationToken)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(4), cancellationToken);
            }
            catch (OperationCanceledException)
            {
                Cancelled.AddOrUpdate(tenant.Slug!, 1, (_, n) => n + 1);
                throw;
            }

            return new DatasetResult([], DateTimeOffset.UtcNow);
        }
    }

    internal abstract class FakeWidget(string key, string dataset, WidgetSize[] sizes) : IWidgetDefinition
    {
        public string Key => key;
        public WidgetArea Area => WidgetArea.Time;
        public WidgetVisual Visual => WidgetVisual.Kpi;
        public IReadOnlyList<WidgetSize> Sizes => sizes;
        public WidgetSize DefaultSize => sizes[0];
        public virtual IReadOnlyList<WidgetSetting> Settings => [];
        public IReadOnlyList<string> Datasets => [dataset];
        public IReadOnlyList<string> ExtraPermissions => [];

        public async Task<WidgetResult> RunAsync(WidgetRun run, CancellationToken cancellationToken)
        {
            var result = await run.Data.QueryAsync(dataset, new DatasetQuery([], [DatasetMeasure.Sum("value")]), cancellationToken);
            var value = result.Rows.Sum(r => r.Measures[0]);
            return new WidgetResult(new { value, settings = run.Settings }, result.AsOf, "/time-entries");
        }
    }

    internal sealed class OwnWidget() : FakeWidget("test.own", OwnDataset.DatasetKey, [WidgetSize.S, WidgetSize.M, WidgetSize.L])
    {
        public override IReadOnlyList<WidgetSetting> Settings => [new("period", ["week", "month"], "week")];
    }

    internal sealed class SharedWidgetA() : FakeWidget("test.shared-a", OwnDataset.DatasetKey, [WidgetSize.S]);

    internal sealed class SharedWidgetB() : FakeWidget("test.shared-b", OwnDataset.DatasetKey, [WidgetSize.S]);

    internal sealed class EveryoneWidget() : FakeWidget("test.everyone", EveryoneDataset.DatasetKey, [WidgetSize.M, WidgetSize.L]);

    internal sealed class SlowWidget() : FakeWidget("test.slow", SlowDataset.DatasetKey, [WidgetSize.S]);
}
