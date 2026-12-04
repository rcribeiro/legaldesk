using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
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

    /// <summary>The refusal when the Pre-bill has no billing office (a defensive guard): not <c>no-series</c>, since creating a series would not help.</summary>
    public const string NoBillingOffice = "no-billing-office";

    /// <summary>The Pre-bill's billing office (null: the issue is refused <see cref="NoBillingOffice"/>).</summary>
    public Guid? OfficeId { get; }

    public BusinessCalendar Calendar { get; }

    /// <summary>Today in the Tenant's time zone (§7 D1).</summary>
    public DateOnly IssueDate { get; }

    public static async Task<IssueTerms> LoadAsync(
        BillingDbContext db, IBusinessDays businessDays, ITenantSettings settings, Prebill prebill, DateTimeOffset now, CancellationToken ct)
    {
        var tenant = await businessDays.GetAsync(ct);
        var issueDate = tenant.DayOf(now);
        var arrangement = await db.Arrangements.AsNoTracking().FirstAsync(a => a.Id == prebill.ArrangementId, ct);
        // The Pre-bill's billing office, frozen at generation from its arrangement (§3.4.2, BA §1), never looked up again: SISJURI's
        // pré-fatura carries its office the same way (PRE_FATURA.ORGNCODIG). Generation refuses an arrangement without one, so null is
        // only a Pre-bill from before that rule: refused, never guessed.
        var officeId = prebill.BillingOfficeId;
        var calendar = officeId is null ? tenant : await businessDays.GetAsync(officeId, ct);
        var client = await db.ClientPaymentTerms.AsNoTracking().FirstOrDefaultAsync(t => t.ClientId == prebill.ClientId, ct);
        return new IssueTerms(officeId, calendar, arrangement, client, await settings.GetAsync(ct), issueDate);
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
