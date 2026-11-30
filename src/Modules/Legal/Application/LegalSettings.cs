using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Platform.Configuration.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Legal.Application;

/// <summary>
/// Legal's Tenant Settings (ADR-0044): how Matters and Clients are numbered (ADR-0049, docs/specs/matter-numbering.md).
/// Values live in the Tenant's versioned configuration; read them with <see cref="NumberingPolicy.ReadAsync"/>.
/// </summary>
internal sealed class LegalSettings(LegalDbContext db) : ITenantSettingsProvider
{
    /// <summary><c>client</c> (each Client starts at 1, the default) or <c>tenant</c> (one sequence for the whole firm).</summary>
    public const string MatterNumberScope = "legal.matterNumberScope";

    /// <summary>The Matter Code pattern (<see cref="MatterCodeFormat"/>), default <c>{client}/{number}</c>.</summary>
    public const string MatterCodeFormatKey = "legal.matterCodeFormat";

    /// <summary><c>none</c> (default for new Tenants) or <c>allowed</c> (migrated Tenants): Users may type a code on creation.</summary>
    public const string ManualNumbers = "legal.manualNumbers";

    public const string ScopeClient = "client";
    public const string ScopeTenant = "tenant";
    public const string ManualNone = "none";
    public const string ManualAllowed = "allowed";

    public IReadOnlyList<TenantSettingDefinition> Definitions { get; } =
    [
        new(MatterNumberScope, TenantSettingType.Text, ScopeClient),
        new(MatterCodeFormatKey, TenantSettingType.Text, MatterCodeFormat.Default),
        new(ManualNumbers, TenantSettingType.Text, ManualNone),
    ];

    public async Task<IReadOnlyList<ConfigurationProblem>> ValidateAsync(TenantSettingValues values, IReadOnlyCollection<string> keys, CancellationToken ct)
    {
        var problems = new List<ConfigurationProblem>();
        var scope = values.Text(MatterNumberScope) ?? ScopeClient;
        if (keys.Contains(MatterNumberScope) && scope is not (ScopeClient or ScopeTenant))
        {
            problems.Add(new($"settings.{MatterNumberScope}", "invalid-scope", "Choose per Client or for the whole firm."));
        }

        if (keys.Contains(ManualNumbers) && values.Text(ManualNumbers) is { } manual && manual is not (ManualNone or ManualAllowed))
        {
            problems.Add(new($"settings.{ManualNumbers}", "invalid-manual-numbers", "Choose whether codes may be typed."));
        }

        if (keys.Contains(MatterCodeFormatKey) || keys.Contains(MatterNumberScope))
        {
            var format = MatterCodeFormat.TryParse(values.Text(MatterCodeFormatKey) ?? MatterCodeFormat.Default, out var problem);
            if (format is null)
            {
                problems.Add(new($"settings.{MatterCodeFormatKey}", problem!, problem switch
                {
                    "format-needs-number" => "The format must contain {number} once.",
                    "format-needs-separator" => "Put a separator (/ - . _) between {client} and {number}.",
                    _ => "Use {client}, {number} or {number:N}, the separators / - . _ and letters, in at most 40 characters.",
                }));
            }
            else if (!format.HasClient && scope == ScopeClient)
            {
                problems.Add(new($"settings.{MatterCodeFormatKey}", "format-needs-client", "With numbering per Client the format must contain {client}."));
            }
            else if (!format.HasClient && await NumbersRepeatAsync(ct))
            {
                // Without the client code, two Clients' Matters with the same number would share a code.
                problems.Add(new($"settings.{MatterCodeFormatKey}", "matter-code-collision", "Matters of different Clients share numbers: the format must contain {client}."));
            }
        }

        return problems;
    }

    /// <summary>Whether two Matters share a number (one grouped read of the Matter numbers, only when a setting changes).</summary>
    private Task<bool> NumbersRepeatAsync(CancellationToken ct) =>
        db.Matters.AsNoTracking().GroupBy(m => m.Number).Where(g => g.Count() > 1).AnyAsync(ct);
}

/// <summary>The numbering settings in force, read once per request; a damaged document falls back to the defaults.</summary>
internal sealed record NumberingPolicy(bool TenantWide, MatterCodeFormat Format, bool ManualAllowed)
{
    public static async Task<NumberingPolicy> ReadAsync(ITenantSettings settings, CancellationToken ct)
    {
        var values = await settings.GetAsync(ct);
        var format = MatterCodeFormat.Parse(values.Text(LegalSettings.MatterCodeFormatKey)) ?? MatterCodeFormat.Standard;
        var tenantWide = values.Text(LegalSettings.MatterNumberScope) == LegalSettings.ScopeTenant;
        if (!tenantWide && !format.HasClient)
        {
            format = MatterCodeFormat.Standard;
        }

        return new(tenantWide, format, values.Text(LegalSettings.ManualNumbers) == LegalSettings.ManualAllowed);
    }

    public string CounterKey(Guid clientId) => TenantWide ? "matter" : $"matter:{clientId}";
}
