using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Billing.Preload;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Platform.DataIssues.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>
/// Billing's records with Data Issues (ADR-0028): Rate Tables, Rate Rules, a Matter's Rate Terms (the record is the Matter) and
/// the valuations the Parity Run flagged (the record is the Time Entry). Labels and links for the Data Issues list.
/// </summary>
internal sealed class BillingDataIssueRecords(BillingDbContext db, IMatterDirectory matters) : IDataIssueRecords
{
    public const string ValuationEntity = "time-entry-valuation";

    public IReadOnlyCollection<string> Entities { get; } = [RatesPreload.TableEntity, RatesPreload.RuleEntity, RatesPreload.TermsEntity, ValuationEntity];

    public async Task<IReadOnlyDictionary<Guid, DataIssueRecord>> DescribeAsync(string entity, IReadOnlyCollection<Guid> recordIds, CancellationToken ct)
    {
        var result = new Dictionary<Guid, DataIssueRecord>();
        foreach (var chunk in recordIds.Chunk(500))
        {
            switch (entity)
            {
                case RatesPreload.TableEntity:
                    foreach (var t in await db.RateTables.AsNoTracking().Where(t => chunk.Contains(t.Id)).Select(t => new { t.Id, t.Code, t.Name }).ToListAsync(ct))
                    {
                        result[t.Id] = new($"{t.Code} · {t.Name}", $"/rates/tables/{t.Id}");
                    }

                    break;
                case RatesPreload.RuleEntity:
                    foreach (var r in await db.RateRules.AsNoTracking().Where(r => chunk.Contains(r.Id)).ToListAsync(ct))
                    {
                        result[r.Id] = new($"{r.LegacyId ?? r.Id.ToString()}", r.ScopeKind == RateScope.Matter ? $"/matters/{r.ScopeId}" : "/rates/rules");
                    }

                    break;
                case RatesPreload.TermsEntity:
                    foreach (var m in (await matters.GetAsync(chunk, ct)).Values)
                    {
                        result[m.Id] = new($"{(string.IsNullOrEmpty(m.Code) ? $"{m.ClientCode}/{m.Number}" : m.Code)} · {m.Title}", $"/matters/{m.Id}");
                    }

                    break;
                case ValuationEntity:
                    foreach (var p in (await db.ValuationParity.AsNoTracking().Where(p => chunk.Contains(p.TimeEntryId)).ToListAsync(ct))
                        .GroupBy(p => p.TimeEntryId).Select(g => g.MaxBy(p => p.RunAt)!))
                    {
                        result[p.TimeEntryId] = new($"{p.LegacyId} · {Months.Text(p.Month)}", $"/matters/{p.MatterId}");
                    }

                    break;
            }
        }

        return result;
    }

    public Task OpenIssuesChangedAsync(string entity, IReadOnlyDictionary<Guid, int> openIssues, CancellationToken ct) => Task.CompletedTask;

    /// <summary>Rates and values are money: their issues need <c>billing.view-amounts</c> (legacy values carry legacy rates), the rest <c>rates.view</c>.</summary>
    public string? ReadPermission(string entity) =>
        entity == ValuationEntity ? LegalDesk.Platform.Identity.Contracts.Permissions.BillingViewAmounts : LegalDesk.Platform.Identity.Contracts.Permissions.RatesView;
}
