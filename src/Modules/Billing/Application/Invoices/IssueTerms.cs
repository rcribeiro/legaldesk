using System.Linq.Expressions;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Calendar.Contracts;
using LegalDesk.Platform.Configuration.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Invoices;

/// <summary>A Payor's due date and where its rule came from (<c>Payor</c>, <c>Arrangement</c>, <c>Default</c>).</summary>
public sealed record PayorDue(DateOnly DueDate, PaymentTerms? Terms, string Origin, int? DefaultDays);

/// <summary>
/// What a Pre-bill's issue needs to date its documents (docs/specs/invoices.md §3.5 "For Issuance"): each Payor's billing office (frozen
/// on the Pre-bill per Payor, <see cref="OfficeOf"/>), each office's calendar (<see cref="IBusinessDays.GetAsync(Guid?, CancellationToken)"/>,
/// never the Tenant's), the Payment Terms of the arrangement and its Payors, the Client's own days and the Tenant Settings. Read once per
/// Pre-bill (a handful of queries, one calendar per office, cached); the issue job and the issue dialog's preview use the same rules, so
/// the dialog shows the date the job will write.
/// </summary>
internal sealed class IssueTerms
{
    private readonly BillingArrangement arrangement;
    private readonly ClientPaymentTerms? client;
    private readonly TenantSettingValues values;
    private readonly IReadOnlyDictionary<Guid, BusinessCalendar> calendars;

    private IssueTerms(
        Guid? officeId, BusinessCalendar calendar, IReadOnlyDictionary<Guid, BusinessCalendar> calendars, BillingArrangement arrangement, ClientPaymentTerms? client,
        TenantSettingValues values, DateOnly issueDate)
    {
        OfficeId = officeId;
        Calendar = calendar;
        this.calendars = calendars;
        this.arrangement = arrangement;
        this.client = client;
        this.values = values;
        IssueDate = issueDate;
    }

    /// <summary>The refusal when the Pre-bill has no billing office (a defensive guard): not <c>no-series</c>, since creating a series would not help.</summary>
    public const string NoBillingOffice = "no-billing-office";

    /// <summary>The Pre-bill's billing office: the arrangement's, frozen at generation.</summary>
    public Guid? OfficeId { get; }

    /// <summary>The calendar of the Pre-bill's billing office (the Tenant's when it has none).</summary>
    public BusinessCalendar Calendar { get; }

    /// <summary>
    /// The billing office of a Payor's document (invoices.md §3.3): the one frozen on its row at generation (its own office, else the
    /// arrangement's), else, on rows from before 2026-12-04, the Pre-bill's. Null: the issue is refused <see cref="NoBillingOffice"/>.
    /// </summary>
    public static Guid? OfficeOf(PrebillPayorTotal payor, Prebill prebill) => payor.BillingOfficeId ?? prebill.BillingOfficeId;

    /// <summary>The refusal when another issue still has the Pre-bill pending (queued or running): it is never queued twice (§3.4.5).</summary>
    public const string AlreadyIssuing = "already-issuing";

    /// <summary>The refusal while the Pre-bill's amounts are being recalculated (a respread not yet clean).</summary>
    public const string Recalculating = "recalculating";

    /// <summary>
    /// The rules the issue job applies and the bulk issue's check (§3.4.5 "Known refusals") announces, written once so they can't drift:
    /// the series choice of a document (fees; the Pre-bill's currency against the platform's), amounts being recalculated, entries still
    /// being marked by the previous act, and a pending unit of another issue.
    /// </summary>
    public static SeriesChoiceInput SeriesChoice(SeriesDocument document, string currency, IReadOnlyList<SeriesKind> activeKinds) =>
        new(document, currency, BillingArrangement.DefaultCurrency, true, false, activeKinds);

    /// <summary>Whether an office with these active kinds numbers the document for a Pre-bill in <paramref name="currency"/>.</summary>
    public static bool HasSeries(SeriesDocument document, string currency, IReadOnlyList<SeriesKind> activeKinds) =>
        InvoiceSeries.Choose(SeriesChoice(document, currency, activeKinds)) is not null;

    /// <summary>A respread of the Pre-bill's totals not yet applied (<see cref="Recalculating"/>).</summary>
    public static readonly Expression<Func<PrebillTotalsRow, bool>> IsRecalculating = t => t.RespreadGeneration != t.CleanGeneration;

    /// <summary>The previous act's item status not yet applied (<c>items-still-marking</c>, §3.4.1).</summary>
    public static readonly Expression<Func<Prebill, bool>> IsMarking = p => p.ItemStatusDone < p.ItemStatusGeneration;

    /// <summary>The Pre-bills with a unit still pending in a queued or running request (<see cref="AlreadyIssuing"/>); a semi-join by the unit's prebill_id index.</summary>
    public static IQueryable<Guid> Pending(BillingDbContext db) =>
        db.IssueRequestUnits.Where(u => u.Outcome == IssueUnitOutcome.Pending
            && db.IssueRequests.Any(r => r.Id == u.RequestId && (r.State == IssueRequestState.Queued || r.State == IssueRequestState.Running)))
            .Select(u => u.PrebillId);

    /// <summary>Today in the Tenant's time zone (§7 D1).</summary>
    public DateOnly IssueDate { get; }

    /// <param name="offices">The Payors' billing offices (<see cref="OfficeOf"/>), whose calendars <see cref="For"/> dates on.</param>
    public static async Task<IssueTerms> LoadAsync(
        BillingDbContext db, IBusinessDays businessDays, ITenantSettings settings, Prebill prebill, IEnumerable<Guid?> offices, DateTimeOffset now, CancellationToken ct)
    {
        var tenant = await businessDays.GetAsync(ct);
        var issueDate = tenant.DayOf(now);
        var arrangement = await db.Arrangements.AsNoTracking().FirstAsync(a => a.Id == prebill.ArrangementId, ct);
        // The Pre-bill's billing office, frozen at generation from its arrangement (§3.4.2, BA §1), never looked up again: SISJURI's
        // pré-fatura carries its office the same way (PRE_FATURA.ORGNCODIG). Generation refuses an arrangement without one, so null is
        // only a Pre-bill from before that rule: refused, never guessed.
        var officeId = prebill.BillingOfficeId;
        var calendar = officeId is null ? tenant : await businessDays.GetAsync(officeId, ct);
        var calendars = new Dictionary<Guid, BusinessCalendar>();
        if (officeId is { } own)
        {
            calendars[own] = calendar;
        }

        foreach (var office in offices.OfType<Guid>().Distinct().Where(o => !calendars.ContainsKey(o)))
        {
            calendars[office] = await businessDays.GetAsync(office, ct); // a handful at most: one per office a Payor bills from
        }

        var client = await db.ClientPaymentTerms.AsNoTracking().FirstOrDefaultAsync(t => t.ClientId == prebill.ClientId, ct);
        return new IssueTerms(officeId, calendar, calendars, arrangement, client, await settings.GetAsync(ct), issueDate);
    }

    /// <summary>
    /// The due date of the Payor <paramref name="payorId"/>'s document in <paramref name="currency"/>: its own Payment Terms, else the
    /// arrangement's, else the default days (the Client's own by currency, else the Tenant's), with <see cref="PaymentTerms.DueDate(DateOnly, PaymentTerms?, int, BusinessCalendar, bool)"/>
    /// on the calendar of the Payor's billing office <paramref name="officeId"/> (loaded by <see cref="LoadAsync"/>).
    /// </summary>
    public PayorDue For(Guid payorId, string currency, Guid? officeId)
    {
        var calendar = officeId is { } o && calendars.TryGetValue(o, out var officeCalendar) ? officeCalendar : Calendar;
        var own = arrangement.PayorsInOrder().FirstOrDefault(p => p.Id == payorId)?.PaymentTermsOverride;
        var (terms, origin) = own is not null ? (own, "Payor") : arrangement.PaymentTerms is { } t ? (t, "Arrangement") : ((PaymentTerms?)null, "Default");
        var foreign = !string.Equals(currency, BillingArrangement.DefaultCurrency, StringComparison.OrdinalIgnoreCase);
        var days = PaymentTerms.DefaultDays(foreign, client?.DaysNational, client?.DaysForeign,
            (int)values.Integer(InvoiceSettings.DefaultDueDays), (int)values.Integer(InvoiceSettings.DefaultDueDaysForeign));
        var due = PaymentTerms.DueDate(IssueDate, terms, days, calendar, values.Boolean(InvoiceSettings.DueDateNextBusinessDay));
        return new PayorDue(due, terms, origin, terms is null ? days : null);
    }

    /// <summary>How many days old a kept rate may be before the issue dialog warns (<c>billing.exchangeRateAgeWarningDays</c>; 0 = never).</summary>
    public int RateAgeWarningDays => (int)values.Integer(InvoiceSettings.ExchangeRateAgeWarningDays);
}
