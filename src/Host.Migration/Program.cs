using System.Text.Json;
using LegalDesk.Host.Migration;

// Pre-load a Tenant from LegalDesk 12 (ADR-0017):
//   LEGACY_CONNECTION="User Id=...;Password=...;Data Source=host:1521/SERVICE" \
//   dotnet run --project src/Host.Migration -- preload --tenant <slug> [--name "<Tenant name>"] [--legacy-schema LDESK] [--dry-run] [--report preload.json]
// The target database comes from the usual configuration (ConnectionStrings__LegalDesk, Database__Provider).
// The legacy connection string is read from the environment only, so it never lands in shell history or logs.
// Reports hold counts, codes and legacy IDs, never personal data (ADR-0025).

// Structure only (code and DDL, never rows) of named legacy objects:
//   LEGACY_CONNECTION=... dotnet run --project src/Host.Migration -- structure --objects SSJR.CAD_PK_HISTORICO,FAT_CORRECAOINDICE [--output structure.txt]

// Settings as aggregates (global value, and how many exceptions hold each value; never codes) of named preferences:
//   LEGACY_CONNECTION=... dotnet run --project src/Host.Migration -- settings --keys SUGVENCNAC,LD_BACKOFFICE [--legacy-schema LDESK] [--output settings.txt]

var legacy = Environment.GetEnvironmentVariable("LEGACY_CONNECTION");
if (args.Length > 0 && args[0] == "structure")
{
    var objects = Array.IndexOf(args, "--objects") is var o and >= 0 && o + 1 < args.Length ? args[o + 1] : null;
    var output = Array.IndexOf(args, "--output") is var f and >= 0 && f + 1 < args.Length ? args[f + 1] : null;
    if (string.IsNullOrWhiteSpace(objects) || string.IsNullOrWhiteSpace(legacy))
    {
        Console.Error.WriteLine("Usage (LEGACY_CONNECTION in the environment): structure --objects NAME1,OWNER.NAME2 [--output <file.txt>]");
        return 64;
    }

    var source = new OracleLegacySource(legacy, "LDESK");
    var text = new StringWriter();
    await new LegacyStructure(source.QueryAsync).WriteAsync(
        objects.Split(',', StringSplitOptions.RemoveEmptyEntries), text,
        OracleLegacySource.OracleSchemas.ToHashSet(StringComparer.Ordinal), CancellationToken.None);
    Console.Write(text.ToString());
    if (output is not null)
    {
        await File.WriteAllTextAsync(output, text.ToString());
    }

    return 0;
}

if (args.Length > 0 && args[0] == "settings")
{
    var keys = Array.IndexOf(args, "--keys") is var k and >= 0 && k + 1 < args.Length ? args[k + 1] : null;
    var output = Array.IndexOf(args, "--output") is var f and >= 0 && f + 1 < args.Length ? args[f + 1] : null;
    var ldesk = Array.IndexOf(args, "--legacy-schema") is var l and >= 0 && l + 1 < args.Length ? args[l + 1] : "LDESK";
    if (string.IsNullOrWhiteSpace(keys) || string.IsNullOrWhiteSpace(legacy))
    {
        Console.Error.WriteLine("Usage (LEGACY_CONNECTION in the environment): settings --keys NAME1,NAME2 [--legacy-schema LDESK] [--output <file.txt>]");
        return 64;
    }

    var source = new OracleLegacySource(legacy, ldesk);
    var text = new StringWriter();
    await new LegacySettings(source.QueryAsync, "SSJR", ldesk).WriteAsync(
        keys.Split(',', StringSplitOptions.RemoveEmptyEntries), text, DateTimeOffset.Now, CancellationToken.None);
    Console.Write(text.ToString());
    if (output is not null)
    {
        await File.WriteAllTextAsync(output, text.ToString());
    }

    return 0;
}

var options = PreloadOptions.Parse(args);
if (options is null)
{
    Console.Error.WriteLine("Usage: preload --tenant <slug> [--name <Tenant name>] [--legacy-schema LDESK] [--dry-run] [--report <file.json>] [--details <file.csv>]");
    Console.Error.WriteLine("   or: structure --objects NAME1,OWNER.NAME2 [--output <file.txt>]");
    Console.Error.WriteLine("   or: settings --keys NAME1,NAME2 [--legacy-schema LDESK] [--output <file.txt>]");
    return 64;
}
if (string.IsNullOrWhiteSpace(legacy))
{
    Console.Error.WriteLine("Set LEGACY_CONNECTION to the legacy Oracle connection string (environment only).");
    return 64;
}

var configuration = new ConfigurationBuilder()
    .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json"), optional: true)
    .AddEnvironmentVariables()
    .Build();
await using var services = PreloadRunner.BuildServices(configuration);
var report = await PreloadRunner.RunAsync(
    services, options.Tenant, options.Name ?? options.Tenant, legacy, options.LegacySchema, options.DryRun, CancellationToken.None);

PreloadSummary.Print(report, options.DryRun);
if (options.ReportPath is { } path)
{
    await File.WriteAllTextAsync(path, JsonSerializer.Serialize(PreloadSummary.ToJson(report), new JsonSerializerOptions { WriteIndented = true }));
    Console.WriteLine($"Report: {path}");
}
if (options.DetailsPath is { } details)
{
    // Personal data (names, tax IDs) for the person who holds the copy: never printed, never shared (ADR-0025).
    await File.WriteAllTextAsync(details, PreloadSummary.ToDetailsCsv(report), new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
}
return report.Ready ? 0 : 2;

internal sealed record PreloadOptions(
    string Tenant, string? Name, string LegacySchema, bool DryRun, string? ReportPath, string? DetailsPath)
{
    public static PreloadOptions? Parse(string[] args)
    {
        if (args.Length == 0 || args[0] != "preload")
        {
            return null;
        }

        string? Value(string flag) => Array.IndexOf(args, flag) is var i and >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        return Value("--tenant") is { } tenant
            ? new PreloadOptions(tenant, Value("--name"), Value("--legacy-schema") ?? "LDESK", args.Contains("--dry-run"), Value("--report"), Value("--details"))
            : null;
    }
}
