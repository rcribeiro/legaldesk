using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Messaging.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>The names a section mirrors for the navigator (<see cref="PrebillMatter.Name"/>), from the directories' answers.</summary>
internal static class PrebillSectionNames
{
    public static SectionNameSet Of(MatterSummary? matter, IReadOnlyDictionary<Guid, ProfessionalSummary> people) =>
        matter is null
            ? new SectionNameSet(null, null, null, null, null, null, null)
            : new SectionNameSet(matter.ClientId, matter.ClientCode, matter.ClientName, matter.Code, matter.Title, matter.ResponsiblePartnerId,
                matter.ResponsiblePartnerId is { } partner ? people.GetValueOrDefault(partner)?.Name : null);
}

/// <summary>
/// Keeps the names mirrored on the sections (docs/specs/prebill-review-ux-v2.md §11, step 8b2c) in step with the directories while a
/// Pre-bill can still be reviewed again: every state but <i>Cancelada</i> and <i>Faturada</i> (a <i>Minuta emitida</i> may be recalled to
/// <i>Em ajuste</i> and back to review), from the outbox (ADR-0041 §3). Each call first finds which
/// of the records named are on such a Pre-bill (one query, by index); usually none is, and that is all. For the ones that are, it reads
/// the current names once and runs one UPDATE per record over those Pre-bills (≤ <see cref="OutboxIds.PerMessage"/> a message). Idempotent:
/// it writes what the directories say now, so a message handled twice, or late, leaves the same names.
/// </summary>
internal sealed class PrebillSectionNamesRefresh(BillingDbContext db, IMatterDirectory matters, IClientDirectory clients, IProfessionalDirectory professionals, BillingClock clock)
{
    /// <summary>The sections of Pre-bills that carry names and can still be reviewed again.</summary>
    private IQueryable<PrebillMatter> Live => Living(db.PrebillMatters.AsNoTracking());

    /// <summary>
    /// The same condition, repeated in every UPDATE's own WHERE (an EXISTS, no round trip more): a Pre-bill invoiced or canceled between
    /// the check and the UPDATE keeps the names it had.
    /// </summary>
    private IQueryable<PrebillMatter> Living(IQueryable<PrebillMatter> sections) => sections.Where(s => db.Prebills.Any(p => p.Id == s.PrebillId && p.SectionNames
        && p.State != PrebillState.Canceled && p.State != PrebillState.Invoiced));

    /// <summary>Matters whose code, title, Client or Responsible Partner changed.</summary>
    public async Task MattersAsync(IReadOnlyList<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0)
        {
            return;
        }

        var live = await Live.Where(s => ids.Contains(s.MatterId)).Select(s => new { s.MatterId, s.PrebillId }).Distinct().ToListAsync(ct);
        if (live.Count == 0)
        {
            return;
        }

        var found = await matters.GetAsync(live.Select(l => l.MatterId).Distinct().ToList(), ct);
        var partners = found.Values.Select(m => m.ResponsiblePartnerId).OfType<Guid>().Distinct().ToList();
        var people = partners.Count == 0 ? new Dictionary<Guid, ProfessionalSummary>() : await professionals.GetAsync(partners, clock.Today, ct);
        foreach (var group in live.GroupBy(l => l.MatterId))
        {
            var names = PrebillSectionNames.Of(found.GetValueOrDefault(group.Key), people).Keyed();
            var prebills = group.Select(l => l.PrebillId).ToList();
            await Living(db.PrebillMatters.Where(s => s.MatterId == group.Key && prebills.Contains(s.PrebillId))).ExecuteUpdateAsync(u => u
                .SetProperty(s => s.ClientId, names.ClientId)
                .SetProperty(s => s.ClientCode, names.ClientCode)
                .SetProperty(s => s.ClientName, names.ClientName)
                .SetProperty(s => s.MatterCode, names.MatterCode)
                .SetProperty(s => s.MatterTitle, names.MatterTitle)
                .SetProperty(s => s.ResponsiblePartnerId, names.ResponsiblePartnerId)
                .SetProperty(s => s.ResponsiblePartnerName, names.ResponsiblePartnerName), ct);
        }
    }

    /// <summary>Clients whose code or name changed.</summary>
    public async Task ClientsAsync(IReadOnlyList<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0)
        {
            return;
        }

        var live = await Live.Where(s => s.ClientId != null && ids.Contains(s.ClientId.Value)).Select(s => new { ClientId = s.ClientId!.Value, s.PrebillId })
            .Distinct().ToListAsync(ct);
        if (live.Count == 0)
        {
            return;
        }

        var found = await clients.GetAsync(live.Select(l => l.ClientId).Distinct().ToList(), ct);
        foreach (var group in live.GroupBy(l => l.ClientId))
        {
            if (!found.TryGetValue(group.Key, out var client))
            {
                continue;
            }

            var code = PrebillMatter.Key(client.Code, PrebillMatter.CodeKeyMaxLength);
            var name = PrebillMatter.Key(client.Name, PrebillMatter.NameKeyMaxLength);
            var prebills = group.Select(l => l.PrebillId).ToList();
            await Living(db.PrebillMatters.Where(s => s.ClientId == group.Key && prebills.Contains(s.PrebillId)))
                .ExecuteUpdateAsync(u => u.SetProperty(s => s.ClientCode, code).SetProperty(s => s.ClientName, name), ct);
        }
    }

    /// <summary>Professionals whose name changed: as Responsible Partner and as Section Reviewer.</summary>
    public async Task ProfessionalsAsync(IReadOnlyList<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0)
        {
            return;
        }

        var asPartner = await Live.Where(s => s.ResponsiblePartnerId != null && ids.Contains(s.ResponsiblePartnerId.Value))
            .Select(s => new { Id = s.ResponsiblePartnerId!.Value, s.PrebillId }).Distinct().ToListAsync(ct);
        var asReviewer = await Live.Where(s => s.ReviewerProfessionalId != null && ids.Contains(s.ReviewerProfessionalId.Value))
            .Select(s => new { Id = s.ReviewerProfessionalId!.Value, s.PrebillId }).Distinct().ToListAsync(ct);
        if (asPartner.Count == 0 && asReviewer.Count == 0)
        {
            return;
        }

        var people = await professionals.GetAsync(asPartner.Concat(asReviewer).Select(l => l.Id).Distinct().ToList(), clock.Today, ct);
        foreach (var group in asPartner.GroupBy(l => l.Id))
        {
            var name = PrebillMatter.Key(people.GetValueOrDefault(group.Key)?.Name, PrebillMatter.NameKeyMaxLength);
            var prebills = group.Select(l => l.PrebillId).ToList();
            await Living(db.PrebillMatters.Where(s => s.ResponsiblePartnerId == group.Key && prebills.Contains(s.PrebillId)))
                .ExecuteUpdateAsync(u => u.SetProperty(s => s.ResponsiblePartnerName, name), ct);
        }

        foreach (var group in asReviewer.GroupBy(l => l.Id))
        {
            var name = PrebillMatter.Key(people.GetValueOrDefault(group.Key)?.Name, PrebillMatter.NameKeyMaxLength);
            var prebills = group.Select(l => l.PrebillId).ToList();
            await Living(db.PrebillMatters.Where(s => s.ReviewerProfessionalId == group.Key && prebills.Contains(s.PrebillId)))
                .ExecuteUpdateAsync(u => u.SetProperty(s => s.ReviewerName, name), ct);
        }
    }

    /// <summary>Persons renamed: as the Person of a Client, and of a Professional without a display name.</summary>
    public async Task PersonsAsync(IReadOnlyList<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0)
        {
            return;
        }

        await ClientsAsync((await clients.OfPersonsAsync(ids, ct)).Select(c => c.Id).ToList(), ct);
        await ProfessionalsAsync(await professionals.IdsOfPersonsAsync(ids, ct), ct);
    }
}

/// <summary>Legal's <c>matter-changed</c>: the sections of those Matters, or of those Clients, get the current names.</summary>
internal sealed class MatterChangedHandler(PrebillSectionNamesRefresh refresh) : IOutboxHandler
{
    public string Kind => MatterChanged.Kind;

    public async Task<bool> HandleAsync(OutboxMessage message, Func<Task> saveProgress, DateTimeOffset deadline, CancellationToken cancellationToken)
    {
        await refresh.MattersAsync(OutboxIds.Read(message.Scope, MatterChanged.Matters), cancellationToken);
        await refresh.ClientsAsync(OutboxIds.Read(message.Scope, MatterChanged.Clients), cancellationToken);
        return true;
    }
}

/// <summary>Legal's <c>person-renamed</c>: the sections that name those Persons as Client, Responsible Partner or Section Reviewer.</summary>
internal sealed class PersonRenamedHandler(PrebillSectionNamesRefresh refresh) : IOutboxHandler
{
    public string Kind => PersonRenamed.Kind;

    public async Task<bool> HandleAsync(OutboxMessage message, Func<Task> saveProgress, DateTimeOffset deadline, CancellationToken cancellationToken)
    {
        await refresh.PersonsAsync(OutboxIds.Read(message.Scope, PersonRenamed.Persons), cancellationToken);
        return true;
    }
}

/// <summary>Time &amp; Expense's <c>professional-renamed</c>: the sections that name those Professionals.</summary>
internal sealed class ProfessionalRenamedHandler(PrebillSectionNamesRefresh refresh) : IOutboxHandler
{
    public string Kind => ProfessionalRenamed.Kind;

    public async Task<bool> HandleAsync(OutboxMessage message, Func<Task> saveProgress, DateTimeOffset deadline, CancellationToken cancellationToken)
    {
        await refresh.ProfessionalsAsync(OutboxIds.Read(message.Scope, ProfessionalRenamed.Professionals), cancellationToken);
        return true;
    }
}
