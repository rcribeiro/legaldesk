using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Platform.Configuration.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>
/// A Client's default Payment Terms as the API shows them, with the firm's default days that apply when the Client has none
/// (Tenant Settings <c>billing.defaultDueDays.*</c>).
/// </summary>
public sealed record ClientPaymentTermsView(Guid ClientId, int Version, PaymentTerms? Terms, int TenantDays, int TenantDaysForeign, bool Migrated);

/// <summary>
/// A Client's default Payment Terms (docs/specs/invoices.md §3.5): read and changed on the Client's page; copied to each Billing
/// Arrangement created for the Client. Removing them leaves the firm's default days. Changing them never changes an existing
/// arrangement (each has its own copy).
/// </summary>
internal sealed class ClientPaymentTermsService(BillingDbContext db, BillingClock clock, IClientDirectory clients, ITenantSettings settings)
{
    public static async Task<PaymentTerms?> DefaultOfAsync(BillingDbContext db, Guid clientId, CancellationToken ct) =>
        PaymentTermsCodec.Read(await db.ClientPaymentTerms.AsNoTracking().Where(t => t.ClientId == clientId).Select(t => t.TermsJson).FirstOrDefaultAsync(ct));

    public async Task<ClientPaymentTermsView?> GetAsync(Guid clientId, CancellationToken ct)
    {
        if (!(await clients.GetAsync([clientId], ct)).ContainsKey(clientId))
        {
            return null;
        }

        var row = await db.ClientPaymentTerms.AsNoTracking().FirstOrDefaultAsync(t => t.ClientId == clientId, ct);
        var values = await settings.GetAsync(ct);
        return new(clientId, row?.Version ?? 0, row?.Terms, (int)values.Integer(InvoiceSettings.DefaultDueDays), (int)values.Integer(InvoiceSettings.DefaultDueDaysForeign),
            row?.LegacySource is not null);
    }

    public async Task<Outcome<ClientPaymentTermsView>> SaveAsync(Guid clientId, int version, PaymentTerms? terms, Actor actor, CancellationToken ct)
    {
        if (!(await clients.GetAsync([clientId], ct)).ContainsKey(clientId))
        {
            return Outcome<ClientPaymentTermsView>.Missing();
        }

        if (terms?.Problems("terms") is { Count: > 0 } problems)
        {
            return Outcome<ClientPaymentTermsView>.Invalid(problems.Select(p => new FieldProblem(p.Path, p.Code, BillingArrangementService.PaymentTermsMessage(p.Code))).ToList());
        }

        var row = await db.ClientPaymentTerms.FirstOrDefaultAsync(t => t.ClientId == clientId, ct);
        if ((row?.Version ?? 0) != version)
        {
            return Outcome<ClientPaymentTermsView>.Conflict();
        }

        if (terms is null)
        {
            if (row is not null)
            {
                db.ClientPaymentTerms.Remove(row);
            }
        }
        else if (row is null)
        {
            db.ClientPaymentTerms.Add(ClientPaymentTerms.Create(clientId, terms, actor.Login, clock.Now));
        }
        else
        {
            row.Change(terms, actor.Login, clock.Now);
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return Outcome<ClientPaymentTermsView>.Conflict(); // another save of the same Client got there first
        }

        return Outcome<ClientPaymentTermsView>.Ok((await GetAsync(clientId, ct))!);
    }
}
