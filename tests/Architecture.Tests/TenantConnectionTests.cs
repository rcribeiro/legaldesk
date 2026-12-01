using System.Text.RegularExpressions;

namespace LegalDesk.Architecture.Tests;

/// <summary>
/// Every connection to the platform's database comes from a Tenant-scoped DbContext (TenantDatabase, ADR-0026 "Schema per
/// Tenant"), whose interceptors set the Tenant's schema on open. A connection made any other way would see whatever schema
/// its pooled session last had: on Oracle, ODP.NET keeps CURRENT_SCHEMA across pool uses, so it could read the previous
/// borrower's Tenant. Opening an EF connection directly (not through <c>Database.OpenConnection</c>) skips the interceptors
/// the same way.
/// </summary>
public sealed partial class TenantConnectionTests
{
    // Only these files may create connections or data sources: the shared pool itself, and the Pre-load's reader of the
    // legacy Oracle database (another database, never a Tenant schema).
    private static readonly string[] Allowed =
    [
        "src/Platform/Tenancy.Contracts/TenantDatabase.cs",
        "src/Host.Migration/OracleLegacySource.cs",
    ];

    [Fact]
    public void Only_the_shared_pool_creates_database_connections()
    {
        var root = RepositoryRoot();
        var violations = Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
            .Select(path => (Path: Path.GetRelativePath(root, path).Replace('\\', '/'), Text: File.ReadAllText(path)))
            .Where(f => !f.Path.Contains("/obj/", StringComparison.Ordinal) && !Allowed.Contains(f.Path, StringComparer.Ordinal))
            .SelectMany(f => RawConnection().Matches(f.Text).Select(m => $"{f.Path}: {m.Value.Trim()}"))
            .ToList();

        Assert.True(violations.Count == 0,
            "Use a Tenant-scoped DbContext (AddTenantDbContext) and Database.OpenConnection(Async), never a raw connection:\n" + string.Join('\n', violations));
    }

    [GeneratedRegex(@"new\s+(Oracle|Npgsql)Connection\s*\(|(Npgsql|Oracle)DataSource(Builder)?\s*\.\s*Create|new\s+NpgsqlDataSourceBuilder\s*\(|GetDbConnection\(\)\s*\.\s*Open")]
    private static partial Regex RawConnection();

    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "LegalDesk.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("LegalDesk.sln not found above the test output folder.");
    }
}
