using LegalDesk.Platform.Configuration.Contracts;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>
/// The Tenant Settings of Draft Invoices and Invoices (ADR-0044; docs/specs/invoices.md §3.1, §3.5): the due date when an Invoice's
/// Payor has no Payment Terms (SISJURI's old rule: <c>SUGVENCNAC</c> / <c>SUGVENCINTER</c> days after issue, then the next business
/// day, ATU:10437-10441), in the Functional Currency and in another currency; and whether an Invoice is issued from Draft Invoices
/// only once they are approved (SISJURI <c>APROVACAOMINUTA</c>, <c>BF/Frames/EmissaoFaturaSelecaoFA.pas:360-365</c>).
/// </summary>
internal sealed class InvoiceSettings : ITenantSettingsProvider
{
    public const string DefaultDueDays = "billing.defaultDueDays.national";
    public const string DefaultDueDaysForeign = "billing.defaultDueDays.foreign";
    public const string DraftApprovalRequired = "billing.draftApprovalRequired";

    /// <summary>
    /// A due date found by a day of the month or a weekday that falls on a weekend or a Firm Holiday of the billing office moves to the
    /// next business day (owner decision 2026-12-03, invoices.md §7 D3; default on). Off: kept, as SISJURI did (ATU:10444-10448).
    /// </summary>
    public const string DueDateNextBusinessDay = "billing.dueDateNextBusinessDay";

    /// <summary>
    /// Keeping a Pre-bill's frozen Exchange Rate older than this many days asks for confirmation at issue (prebill-review §3.10 item 6, §7 D3;
    /// default 7; 0 = never).
    /// </summary>
    public const string ExchangeRateAgeWarningDays = "billing.exchangeRateAgeWarningDays";

    public IReadOnlyList<TenantSettingDefinition> Definitions { get; } =
    [
        new(DefaultDueDays, TenantSettingType.Integer, Default: 30L, Min: 0, Max: PaymentTermsMax),
        new(DefaultDueDaysForeign, TenantSettingType.Integer, Default: 30L, Min: 0, Max: PaymentTermsMax),
        new(DraftApprovalRequired, TenantSettingType.Boolean, Default: true, TemplateEligible: true), // ADR-0059 §4
        new(DueDateNextBusinessDay, TenantSettingType.Boolean, Default: true),
        new(ExchangeRateAgeWarningDays, TenantSettingType.Integer, Default: 7L, Min: 0, Max: 365),
    ];

    private const int PaymentTermsMax = Domain.PaymentTerms.MaxDays;

    public Task<IReadOnlyList<ConfigurationProblem>> ValidateAsync(TenantSettingValues values, IReadOnlyCollection<string> keys, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ConfigurationProblem>>([]);
}
