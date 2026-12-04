using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Platform.Calendar.Contracts;
using LegalDesk.Platform.Configuration.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Invoices;

/// <summary>A Payor's due date and where its rule came from (<c>Payor</c>, <c>Arrangement</c>, <c>Default</c>).</summary>
public sealed record PayorDue(DateOnly DueDate, PaymentTerms? Terms, string Origin, int? DefaultDays);

/// <summary>
/// What a Pre-bill's issue needs to date its documents (docs/specs/invoices.md §3.5 "For Issuance"): the billing office, its calendar
/// (<see cref="IBusinessDays.GetAsync(Guid?, CancellationToken)"/>, never the Tenant's), the Payment Terms of the arrangement and its
/// Payors, the Client's own days and the Tenant Settings. Read once per Pre-bill (a handful of queries); the issue job and the issue
/// dialog's preview use the same rules, so the dialog shows the date the job will write.
/// </summary>
internal sealed class IssueTerms
{
    private readonly BillingArrangement arrangement;
    private readonly ClientPaymentTerms? client;
    private readonly TenantSettingValues values;

    private IssueTerms(Guid? officeId, BusinessCalendar calendar, BillingArrangement arrangement, ClientPaymentTerms? client, TenantSettingValues values, DateOnly issueDate)
    {
        OfficeId = officeId;
        Calendar = calendar;
        this.arrangement = arrangement;
        this.client = client;
        this.values = values;
        IssueDate = issueDate;
    }

    /// <summary>The refusal when no billing office can be found: not <c>no-series</c>, since creating a series would not help.</summary>
    public const string NoBillingOffice = "no-billing-office";

    /// <summary>The billing office (null: none could be found; the issue is refused <see cref="NoBillingOffice"/>).</summary>
    public Guid? OfficeId { get; }

    public BusinessCalendar Calendar { get; }

    /// <summary>Today in the Tenant's time zone (§7 D1).</summary>
    public DateOnly IssueDate { get; }

    public static async Task<IssueTerms> LoadAsync(
        BillingDbContext db, IMatterDirectory matters, IBusinessDays businessDays, ITenantSettings settings, Prebill prebill, DateTimeOffset now, CancellationToken ct)
    {
        var tenant = await businessDays.GetAsync(ct);
        var issueDate = tenant.DayOf(now);
        var arrangement = await db.Arrangements.AsNoTracking().FirstAsync(a => a.Id == prebill.ArrangementId, ct);
        // The Pre-bill's billing office; else the office of the Matter the arrangement bills fees for in the Pre-bill's own period (the
        // month of FeesTo: a closed engagement's last Pre-bill issued a month later still finds it); else its first section's Matter's
        // office (§3.4.2, §3.5).
        var officeId = prebill.BillingOfficeId
            ?? await ClientPaymentTermsService.BillingOfficeAsync(db, matters, prebill.ArrangementId, prebill.FeesTo, ct)
            ?? await FirstSectionOfficeAsync(db, matters, prebill.Id, ct);
        var calendar = officeId is null ? tenant : await businessDays.GetAsync(officeId, ct);
        var client = await db.ClientPaymentTerms.AsNoTracking().FirstOrDefaultAsync(t => t.ClientId == prebill.ClientId, ct);
        return new IssueTerms(officeId, calendar, arrangement, client, await settings.GetAsync(ct), issueDate);
    }

    private static async Task<Guid?> FirstSectionOfficeAsync(BillingDbContext db, IMatterDirectory matters, Guid prebillId, CancellationToken ct)
    {
        var matterId = await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == prebillId).OrderBy(s => s.Position).Select(s => (Guid?)s.MatterId).FirstOrDefaultAsync(ct);
        return matterId is { } id && (await matters.GetAsync([id], ct)).TryGetValue(id, out var matter) ? matter.OfficeId : null;
    }

    /// <summary>
    /// The due date of the Payor <paramref name="payorId"/>'s document in <paramref name="currency"/>: its own Payment Terms, else the
    /// arrangement's, else the default days (the Client's own by currency, else the Tenant's), with <see cref="PaymentTerms.DueDate(DateOnly, PaymentTerms?, int, BusinessCalendar, bool)"/>.
    /// </summary>
    public PayorDue For(Guid payorId, string currency)
    {
        var own = arrangement.PayorsInOrder().FirstOrDefault(p => p.Id == payorId)?.PaymentTermsOverride;
        var (terms, origin) = own is not null ? (own, "Payor") : arrangement.PaymentTerms is { } t ? (t, "Arrangement") : ((PaymentTerms?)null, "Default");
        var foreign = !string.Equals(currency, BillingArrangement.DefaultCurrency, StringComparison.OrdinalIgnoreCase);
        var days = PaymentTerms.DefaultDays(foreign, client?.DaysNational, client?.DaysForeign,
            (int)values.Integer(InvoiceSettings.DefaultDueDays), (int)values.Integer(InvoiceSettings.DefaultDueDaysForeign));
        var due = PaymentTerms.DueDate(IssueDate, terms, days, Calendar, values.Boolean(InvoiceSettings.DueDateNextBusinessDay));
        return new PayorDue(due, terms, origin, terms is null ? days : null);
    }

    /// <summary>How many days old a kept rate may be before the issue dialog warns (<c>billing.exchangeRateAgeWarningDays</c>; 0 = never).</summary>
    public int RateAgeWarningDays => (int)values.Integer(InvoiceSettings.ExchangeRateAgeWarningDays);
}
