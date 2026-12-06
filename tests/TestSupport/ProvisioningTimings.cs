using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using System.Globalization;
using System.Text;

namespace LegalDesk.TestSupport;

/// <summary>
/// Collects the provisioning times TenantProvisioner records (meter <c>LegalDesk.Tenancy</c>) while a test assembly runs, and
/// prints a summary when its <see cref="DatabaseFixture"/> is disposed: how much of a run is creating Tenants, waiting for the
/// one before, and which modules' migrations cost most. Also appended to the GitHub step summary on CI.
/// </summary>
internal static class ProvisioningTimings
{
    private const string MeterName = "LegalDesk.Tenancy"; // TenantProvisioner.MeterName (TestSupport does not reference Tenancy)

    private static readonly ConcurrentQueue<double> Waits = new();
    private static readonly ConcurrentQueue<double> Runs = new();
    private static readonly ConcurrentDictionary<string, (int Count, double Seconds)> Modules = new(StringComparer.Ordinal);

    // Tenants provisioned per test class, and the tests that provisioned them: how many a Tenant per class would save.
    private static readonly ConcurrentDictionary<string, ConcurrentBag<string>> ByClass = new(StringComparer.Ordinal);
    private static readonly Lock Gate = new();
    private static MeterListener? listener;

    public static void Start()
    {
        lock (Gate)
        {
            if (listener is not null)
            {
                return;
            }

            listener = new MeterListener
            {
                InstrumentPublished = (instrument, l) =>
                {
                    if (instrument.Meter.Name == MeterName)
                    {
                        l.EnableMeasurementEvents(instrument);
                    }
                },
            };
            listener.SetMeasurementEventCallback<double>((instrument, seconds, tags, _) => Record(instrument.Name, seconds, tags));
            listener.Start();
        }
    }

    private static void Record(string instrument, double seconds, ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        switch (instrument)
        {
            case "tenant.provisioning.wait":
                Waits.Enqueue(seconds);
                break;
            case "tenant.provisioning.duration":
                Runs.Enqueue(seconds);
                // The measurement is recorded on the provisioning test's own flow, which carries its xUnit context.
                var context = TestContext.Current;
                ByClass.GetOrAdd(context.TestClass?.TestClassName ?? "(outside a test)", _ => [])
                    .Add(context.Test?.UniqueID ?? "");
                break;
            case "tenant.migration.module.duration":
                var module = "?";
                foreach (var tag in tags)
                {
                    if (tag.Key == "module")
                    {
                        module = tag.Value as string ?? "?";
                    }
                }

                Modules.AddOrUpdate(module, (1, seconds), (_, v) => (v.Count + 1, v.Seconds + seconds));
                break;
        }
    }

    public static void Report(string provider)
    {
        var runs = Runs.ToArray();
        if (runs.Length == 0)
        {
            return;
        }

        Array.Sort(runs);
        var waits = Waits.ToArray();
        var c = CultureInfo.InvariantCulture;
        var text = new StringBuilder();
        text.Append(c, $"Tenant provisioning on {provider} in {AppDomain.CurrentDomain.FriendlyName}: {runs.Length} Tenants, ")
            .Append(c, $"{runs.Sum():F0} s provisioning (p50 {Percentile(runs, 0.5):F1} s, p90 {Percentile(runs, 0.9):F1} s, max {runs[^1]:F1} s), ")
            .Append(c, $"{waits.Sum():F0} s waiting for the catalog or a schema held by another caller, in total.\n")
            .Append("Modules by total migration time: ")
            .AppendJoin(", ", Modules.OrderByDescending(m => m.Value.Seconds)
                .Select(m => string.Create(c, $"{m.Key} {m.Value.Seconds:F0} s ({m.Value.Seconds / m.Value.Count:F2} s each)")))
            .Append('\n');
        if (!ByClass.IsEmpty)
        {
            var classes = ByClass.Select(k => (Class: k.Key[(k.Key.LastIndexOf('.') + 1)..], Tenants: k.Value.Count, Tests: k.Value.Distinct().Count()))
                .OrderByDescending(k => k.Tenants)
                .ToList();
            text.Append(c, $"Tenants per test class: {runs.Length} Tenants in {classes.Count} classes from {classes.Sum(k => k.Tests)} tests; ")
                .Append(c, $"one Tenant per class would provision {classes.Count} ({runs.Length - classes.Count} fewer). Most: ")
                .AppendJoin(", ", classes.Take(8).Select(k => string.Create(c, $"{k.Class} {k.Tenants} Tenants / {k.Tests} tests")))
                .Append('\n');
        }

        Console.Out.Write(text.ToString());
        if (Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY") is { Length: > 0 } summary)
        {
            File.AppendAllText(summary, "\n" + text.ToString().Replace("\n", "\n\n", StringComparison.Ordinal));
        }
    }

    private static double Percentile(double[] sorted, double p) => sorted[Math.Min(sorted.Length - 1, (int)Math.Floor(p * sorted.Length))];
}
