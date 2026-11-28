// Expression-language spike, .NET side: runs ../cases.json with CEL (Cel 0.3.3, telus-labs/cel-net) and JsonLogic
// (JsonLogic 6.2.0, json-everything). Writes ../results-dotnet.json; compare.mjs checks it against the TS results.
// Run: dotnet run -c Release
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cel;
using Json.Logic;

var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../.."));
var doc = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "cases.json")))!;
var cases = doc["cases"]!.AsArray().Select(c => c!).ToList();

// ── Host functions, same semantics as the TS side ─────────────────────────────────────────────────────────────
static double RoundDecimal(double value, long places, MidpointRounding mode) =>
    // Round the shortest round-trip decimal form of the double (so 1.005 is treated as 1.005), as decimal.
    (double)Math.Round(decimal.Parse(value.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture), (int)places, mode);

static string AddBusinessDays(string iso, long n, IEnumerable<string> holidays)
{
    var set = holidays.ToHashSet();
    var d = DateOnly.ParseExact(iso, "yyyy-MM-dd", CultureInfo.InvariantCulture);
    while (n > 0)
    {
        d = d.AddDays(1);
        if (d.DayOfWeek is not DayOfWeek.Saturday and not DayOfWeek.Sunday && !set.Contains(d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))) n--;
    }
    return d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

static long MonthsBetween(string a, string b)
{
    var x = DateOnly.ParseExact(a, "yyyy-MM-dd", CultureInfo.InvariantCulture);
    var y = DateOnly.ParseExact(b, "yyyy-MM-dd", CultureInfo.InvariantCulture);
    return (y.Year - x.Year) * 12 + (y.Month - x.Month) - (y.Day < x.Day ? 1 : 0);
}

// ── CEL ───────────────────────────────────────────────────────────────────────────────────────────────────────
var cel = new CelEnvironment(Array.Empty<Google.Protobuf.Reflection.FileDescriptor>(), null);
cel.RegisterFunction("roundHalfUp", [typeof(double), typeof(long)], a => RoundDecimal((double)a[0]!, (long)a[1]!, MidpointRounding.AwayFromZero));
cel.RegisterFunction("roundAbnt", [typeof(double), typeof(long)], a => RoundDecimal((double)a[0]!, (long)a[1]!, MidpointRounding.ToEven));
cel.RegisterFunction("addBusinessDays", [typeof(string), typeof(long), typeof(object)], a => AddBusinessDays((string)a[0]!, (long)a[1]!, ((System.Collections.IEnumerable)a[2]!).Cast<object>().Select(o => (string)o)));
cel.RegisterFunction("monthsBetween", [typeof(string), typeof(string)], a => MonthsBetween((string)a[0]!, (string)a[1]!));

// JSON → CEL values: objects → dictionaries, arrays → lists, numbers → double (CEL "double"), as in the TS side.
static object? ToCel(JsonNode? n) => n switch
{
    null => null,
    JsonObject o => o.ToDictionary(p => p.Key, p => ToCel(p.Value)),
    JsonArray a => a.Select(ToCel).ToList(),
    JsonValue v when v.TryGetValue<bool>(out var b) => b,
    JsonValue v when v.TryGetValue<string>(out var s) => s,
    JsonValue v => v.GetValue<double>(),
};

static string Show(object? v) => v switch
{
    null => "null",
    bool b => b ? "true" : "false",
    double d => d.ToString("R", CultureInfo.InvariantCulture),
    long or int or BigInteger => Convert.ToString(v, CultureInfo.InvariantCulture)!,
    string s => s,
    JsonNode n => n is JsonValue jv && jv.TryGetValue<string>(out var s2) ? s2 : n.ToJsonString(),
    _ => v.ToString() ?? "",
};

(string? Value, string? Error) RunCel(JsonNode c)
{
    try
    {
        var program = cel.Compile(c["cel"]!.GetValue<string>());
        var vars = (Dictionary<string, object?>)ToCel(c["context"])!;
        return (Show(program.Invoke(vars)), null);
    }
    catch (Exception e) { return (null, e.GetType().Name + ": " + e.Message.Split('\n')[0]); }
}

// JsonLogic .NET carries numbers as decimal; host functions take double like the TS side.
static double Num(JsonNode? n) => double.Parse(n!.ToJsonString(), CultureInfo.InvariantCulture);

// Not in cel-net 0.3.3 (CEL "strings" extension): registered as host functions to see whether member calls resolve.
cel.RegisterFunction("substring", [typeof(string), typeof(long), typeof(long)], a => ((string)a[0]!)[(int)(long)a[1]!..(int)(long)a[2]!]);
cel.RegisterFunction("lowerAscii", [typeof(string)], a => ((string)a[0]!).ToLowerInvariant());

// ── JsonLogic ─────────────────────────────────────────────────────────────────────────────────────────────────
RuleRegistry.AddRule("roundHalfUp", new HostRule(a => RoundDecimal(Num(a[0]), (long)Num(a[1]), MidpointRounding.AwayFromZero)));
RuleRegistry.AddRule("roundAbnt", new HostRule(a => RoundDecimal(Num(a[0]), (long)Num(a[1]), MidpointRounding.ToEven)));
RuleRegistry.AddRule("addBusinessDays", new HostRule(a => AddBusinessDays(a[0]!.GetValue<string>(), (long)Num(a[1]), a[2]!.AsArray().Select(h => h!.GetValue<string>()))));
RuleRegistry.AddRule("monthsBetween", new HostRule(a => MonthsBetween(a[0]!.GetValue<string>(), a[1]!.GetValue<string>())));
RuleRegistry.AddRule("matches", new HostRule(a => System.Text.RegularExpressions.Regex.IsMatch(a[0]!.GetValue<string>(), a[1]!.GetValue<string>())));
RuleRegistry.AddRule("lower", new HostRule(a => a[0]!.GetValue<string>().ToLowerInvariant()));

(string? Value, string? Error) RunJsonLogic(JsonNode c)
{
    try { return (Show(JsonLogic.Apply(c["jsonlogic"]!.DeepClone(), c["context"]!.DeepClone())), null); }
    catch (Exception e) { return (null, e.GetType().Name + ": " + e.Message.Split('\n')[0]); }
}

static string Verdict(JsonNode? expected, (string? Value, string? Error) got)
{
    if (expected is JsonObject o && o.ContainsKey("error")) return got.Error is not null ? "pass" : "FAIL";
    if (got.Error is not null) return "FAIL";
    var want = expected is JsonValue jv && jv.TryGetValue<string>(out var s) ? s : expected!.ToJsonString();
    // Numbers: exact decimal comparison of the shortest representations ("65" == "65.0").
    if (decimal.TryParse(want, NumberStyles.Float, CultureInfo.InvariantCulture, out var w) &&
        decimal.TryParse(got.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var g)) return w == g ? "pass" : "FAIL";
    return want == got.Value ? "pass" : "FAIL";
}

var rows = new JsonArray();
Console.WriteLine($"{"case",-28} {"CEL",-48} JsonLogic");
int celPass = 0, jlPass = 0;
foreach (var c in cases)
{
    var id = c["id"]!.GetValue<string>();
    var rc = RunCel(c);
    var rj = RunJsonLogic(c);
    var vc = Verdict(c["expected"], rc);
    var vj = Verdict(c["expected"], rj);
    celPass += vc == "pass" ? 1 : 0;
    jlPass += vj == "pass" ? 1 : 0;
    string Fmt((string? Value, string? Error) r, string v) => $"{(v == "pass" ? "ok  " : "FAIL")} {(r.Error is not null ? "error: " + r.Error[..Math.Min(50, r.Error.Length)] : r.Value)}";
    Console.WriteLine($"{id,-28} {Fmt(rc, vc),-48} {Fmt(rj, vj)}");
    rows.Add(new JsonObject
    {
        ["id"] = id,
        ["cel"] = new JsonObject { ["value"] = rc.Value, ["error"] = rc.Error, ["verdict"] = vc },
        ["jsonlogic"] = new JsonObject { ["value"] = rj.Value, ["error"] = rj.Error, ["verdict"] = vj },
    });
}

// ── Speed: the same Layout condition as the TS side, compiled once ────────────────────────────────────────────
var bench = cases.First(c => c["id"]!.GetValue<string>() == "layout-show-field");
const int N = 200_000;
var celProgram = cel.Compile(bench["cel"]!.GetValue<string>());
var celVars = (Dictionary<string, object?>)ToCel(bench["context"])!;
for (var i = 0; i < 1000; i++) celProgram.Invoke(celVars);
var sw = Stopwatch.StartNew();
for (var i = 0; i < N; i++) celProgram.Invoke(celVars);
var celNs = sw.Elapsed.TotalNanoseconds / N;
var jlRule = bench["jsonlogic"]!;
var jlData = bench["context"]!;
for (var i = 0; i < 1000; i++) JsonLogic.Apply(jlRule, jlData);
sw.Restart();
for (var i = 0; i < N; i++) JsonLogic.Apply(jlRule, jlData);
var jlNs = sw.Elapsed.TotalNanoseconds / N;

Console.WriteLine($"\npass: CEL {celPass}/{cases.Count}, JsonLogic {jlPass}/{cases.Count}");
Console.WriteLine($"speed (layout condition, compiled): CEL {celNs:F0} ns/eval, JsonLogic {jlNs:F0} ns/eval");
File.WriteAllText(Path.Combine(root, "results-dotnet.json"),
    new JsonObject { ["rows"] = rows, ["speed"] = new JsonObject { ["celNs"] = celNs, ["jlNs"] = jlNs } }.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));

// A JsonLogic custom operator: evaluates its arguments first, then calls the host function.
sealed class HostRule(Func<JsonNode?[], object?> impl) : IRule
{
    public JsonNode? Apply(JsonNode? args, EvaluationContext context)
    {
        var list = args is JsonArray a ? a.Select(x => JsonLogic.Apply(x, context)).ToArray() : [JsonLogic.Apply(args, context)];
        return impl(list) switch
        {
            null => null,
            bool b => JsonValue.Create(b),
            double d => JsonValue.Create(d),
            long l => JsonValue.Create(l),
            string s => JsonValue.Create(s),
            var other => throw new InvalidOperationException($"unsupported result {other.GetType()}"),
        };
    }
}
