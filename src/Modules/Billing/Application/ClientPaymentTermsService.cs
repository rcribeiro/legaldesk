using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.DataIssues.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>
/// A Client's default Payment Terms as the API shows them, with the firm's default days that apply when the Client has none
/// (Tenant Settings <c>billing.defaultDueDays.*</c>).
/// </summary>
public sealed record ClientPaymentTermsView(
    Guid ClientId, int Version, PaymentTerms? Terms, int? DaysNational, int? DaysForeign, int TenantDays, int TenantDaysForeign, bool Migrated);

/// <summary>
/// What the browser needs to show a due date example (invoices.md §3.5): the Tenant's default days and whether a found due date moves
/// to the next business day (Tenant Settings <c>billing.defaultDueDays.*</c>, <c>billing.dueDateNextBusinessDay</c>), and the billing
/// office whose calendar counts the business days (null: the firm's calendar, whole-firm and national holidays).
/// </summary>
public sealed record PaymentTermsRulesView(int TenantDays, int TenantDaysForeign, bool MoveToBusinessDay, Guid? OfficeId = null);

/// <summary>
/// A Client's default Payment Terms and own due days (docs/specs/invoices.md §3.5, §7 D5): read and changed on the Client's page; the
/// terms are copied to each Billing Arrangement created for the Client (changing them never changes an existing arrangement, each has
/// its own copy); the days replace the Tenant's by the Invoice's currency when a Payor has no terms. Removing everything leaves the
/// firm's default days.
/// </summary>
internal sealed class ClientPaymentTermsService(
    BillingDbContext db, BillingClock clock, IClientDirectory clients, IMatterDirectory matters, ITenantSettings settings, IDataIssues dataIssues)
{
    public static async Task<PaymentTerms?> DefaultOfAsync(BillingDbContext db, Guid clientId, CancellationToken ct) =>
        PaymentTermsCodec.Read(await db.ClientPaymentTerms.AsNoTracking().Where(t => t.ClientId == clientId).Select(t => t.TermsJson).FirstOrDefaultAsync(ct));

    /// <summary>The rules for a due date example; with <paramref name="arrangementId"/>, on that arrangement's billing office's calendar.</summary>
    public async Task<PaymentTermsRulesView> RulesAsync(Guid? arrangementId, CancellationToken ct)
    {
        var values = await settings.GetAsync(ct);
        return new((int)values.Integer(InvoiceSettings.DefaultDueDays), (int)values.Integer(InvoiceSettings.DefaultDueDaysForeign),
            values.Boolean(InvoiceSettings.DueDateNextBusinessDay), arrangementId is { } id ? await BillingOfficeAsync(db, matters, id, clock.Today, ct) : null);
    }

    /// <summary>
    /// The billing office whose calendar (<c>IBusinessDays.GetAsync(officeId)</c>) counts an arrangement's due dates (invoices.md §3.5).
    /// Until the arrangement has its own billing office (billing-arrangements.md §1, copied from the Client, a later slice), the Office
    /// of the Matter it bills fees for in <paramref name="today"/>'s month: the Matter it is presented as, else its oldest fees row's
    /// Matter, as LegalDesk 12 (<c>CAD_CASO.ID_ESCRITORIO</c>) and SISJURI (<c>PASTA.ORGNCODIG</c>) take the Caso's office. Null when
    /// there is none: the firm's calendar. Two short queries.
    /// </summary>
    internal static async Task<Guid?> BillingOfficeAsync(BillingDbContext db, IMatterDirectory matters, Guid arrangementId, DateOnly today, CancellationToken ct)
    {
        var month = Months.Start(today);
        var fees = db.Coverage.AsNoTracking()
            .Where(c => c.ArrangementId == arrangementId && c.ItemKind == ItemKind.Fees && c.FromMonth <= month && (c.ToMonth == null || c.ToMonth >= month));
        var presented = await db.Arrangements.AsNoTracking().Where(a => a.Id == arrangementId).Select(a => a.PresentedAsMatterId).FirstOrDefaultAsync(ct);
        var matterId = presented is { } p && await fees.AnyAsync(c => c.MatterId == p, ct)
            ? p
            : await fees.OrderBy(c => c.CreatedAt).ThenBy(c => c.Id).Select(c => (Guid?)c.MatterId).FirstOrDefaultAsync(ct);
        return matterId is { } id && (await matters.GetAsync([id], ct)).TryGetValue(id, out var matter) ? matter.OfficeId : null;
    }

    public async Task<ClientPaymentTermsView?> GetAsync(Guid clientId, CancellationToken ct)
    {
        if (!(await clients.GetAsync([clientId], ct)).ContainsKey(clientId))
        {
            return null;
        }

        var row = await db.ClientPaymentTerms.AsNoTracking().FirstOrDefaultAsync(t => t.ClientId == clientId, ct);
        var values = await settings.GetAsync(ct);
        return new(clientId, row?.Version ?? 0, row?.Terms, row?.DaysNational, row?.DaysForeign, (int)values.Integer(InvoiceSettings.DefaultDueDays),
            (int)values.Integer(InvoiceSettings.DefaultDueDaysForeign), row?.LegacySource is not null);
    }

    public async Task<Outcome<ClientPaymentTermsView>> SaveAsync(
        Guid clientId, int version, PaymentTerms? terms, int? daysNational, int? daysForeign, Actor actor, CancellationToken ct)
    {
        if (!(await clients.GetAsync([clientId], ct)).ContainsKey(clientId))
        {
            return Outcome<ClientPaymentTermsView>.Missing();
        }

        var problems = (terms?.Problems("terms") ?? []).ToList();
        if (daysNational is < 0 or > PaymentTerms.MaxDays)
        {
            problems.Add(("daysNational", "out-of-range"));
        }

        if (daysForeign is < 0 or > PaymentTerms.MaxDays)
        {
            problems.Add(("daysForeign", "out-of-range"));
        }

        if (problems.Count > 0)
        {
            return Outcome<ClientPaymentTermsView>.Invalid(problems.Select(p => new FieldProblem(p.Path, p.Code, BillingArrangementService.PaymentTermsMessage(p.Code))).ToList());
        }

        var row = await db.ClientPaymentTerms.FirstOrDefaultAsync(t => t.ClientId == clientId, ct);
        if ((row?.Version ?? 0) != version)
        {
            return Outcome<ClientPaymentTermsView>.Conflict();
        }

        if (row is null)
        {
            var created = ClientPaymentTerms.Create(clientId, terms, daysNational, daysForeign, actor.Login, clock.Now);
            if (!created.Empty)
            {
                db.ClientPaymentTerms.Add(created);
            }
        }
        else
        {
            row.Change(terms, daysNational, daysForeign, actor.Login, clock.Now);
            if (row.Empty)
            {
                db.ClientPaymentTerms.Remove(row);
            }
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return Outcome<ClientPaymentTermsView>.Conflict(); // another save of the same Client got there first
        }

        // The User set (or removed) the Client's terms: the legacy terms that couldn't be read are settled (ADR-0028).
        await dataIssues.ResolveAsync(BillingDataIssues.Client, clientId, [BillingDataIssues.PaymentTermsInvalid], actor.Login, ct);
        return Outcome<ClientPaymentTermsView>.Ok((await GetAsync(clientId, ct))!);
    }
}
