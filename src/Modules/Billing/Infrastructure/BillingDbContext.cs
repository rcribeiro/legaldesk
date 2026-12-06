using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Platform.Messaging.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace LegalDesk.Modules.Billing.Infrastructure;

/// <summary>
/// The Billing module's tables inside one Tenant schema (ADR-0002).
/// Never call HasDefaultSchema here: the Tenant schema comes from the session (search_path / CURRENT_SCHEMA, ADR-0026).
/// </summary>
public class BillingDbContext(DbContextOptions options) : DbContext(options), LegalDesk.Platform.Tenancy.Contracts.IAfterTenantMigration
{
    /// <summary>Retires the stored Payor × Matter rows of open Pre-bills once the split on read reproduces them (prebill-review §3.8.9).</summary>
    public async Task AfterTenantMigrationAsync(CancellationToken cancellationToken)
    {
        await PrebillPayorAmountRetirement.RunAsync(this, cancellationToken);
        await RetiredIssueCodes.RunAsync(this, cancellationToken);
    }

    public DbSet<FeeType> FeeTypes => Set<FeeType>();
    public DbSet<BillingArrangement> Arrangements => Set<BillingArrangement>();
    public DbSet<BillingCoverage> Coverage => Set<BillingCoverage>();
    public DbSet<ArrangementChange> ArrangementChanges => Set<ArrangementChange>();
    public DbSet<ArrangementPrebillReviewer> ArrangementPrebillReviewers => Set<ArrangementPrebillReviewer>();
    public DbSet<BillingCounter> Counters => Set<BillingCounter>();
    public DbSet<BillingIssue> Issues => Set<BillingIssue>();
    public DbSet<BillingIssueEvent> IssueEvents => Set<BillingIssueEvent>();
    public DbSet<CoverageCheckRequest> CoverageCheckRequests => Set<CoverageCheckRequest>();
    public DbSet<EbillingProfile> EbillingProfiles => Set<EbillingProfile>();
    public DbSet<RateTable> RateTables => Set<RateTable>();
    public DbSet<RateTableVersion> RateTableVersions => Set<RateTableVersion>();
    public DbSet<MatterRateTerms> MatterRateTerms => Set<MatterRateTerms>();
    public DbSet<ClientRateDefault> ClientRateDefaults => Set<ClientRateDefault>();
    public DbSet<ClientInstalmentLeadDays> ClientLeadDays => Set<ClientInstalmentLeadDays>();
    public DbSet<ClientPaymentTerms> ClientPaymentTerms => Set<ClientPaymentTerms>();
    public DbSet<InvoiceNumberingSeries> InvoiceSeries => Set<InvoiceNumberingSeries>();
    public DbSet<InvoiceSeriesReservedRange> InvoiceSeriesReserved => Set<InvoiceSeriesReservedRange>();
    public DbSet<InvoiceSeriesChange> InvoiceSeriesChanges => Set<InvoiceSeriesChange>();
    public DbSet<RateChange> RateChanges => Set<RateChange>();
    public DbSet<RateRule> RateRules => Set<RateRule>();
    public DbSet<TimeEntryValuation> Valuations => Set<TimeEntryValuation>();
    public DbSet<TimeEntryValuationChange> ValuationChanges => Set<TimeEntryValuationChange>();
    public DbSet<ValuationCheckRun> ValuationChecks => Set<ValuationCheckRun>();
    public DbSet<LegalDesk.Platform.Messaging.Contracts.OutboxMessage> Outbox => Set<LegalDesk.Platform.Messaging.Contracts.OutboxMessage>();

    /// <summary>The Pre-load writes rates and valuations itself (and compares them in the Parity Run): it publishes no revaluation.</summary>
    internal bool SuppressOutbox { get; set; }
    public DbSet<LegalDesk.Modules.Billing.Preload.ValuationParityRow> ValuationParity => Set<LegalDesk.Modules.Billing.Preload.ValuationParityRow>();
    public DbSet<LegalDesk.Modules.Billing.Preload.PrebillParityUnitRow> PrebillParityUnits => Set<LegalDesk.Modules.Billing.Preload.PrebillParityUnitRow>();
    public DbSet<LegalDesk.Modules.Billing.Preload.PrebillParityAmountRow> PrebillParityAmounts => Set<LegalDesk.Modules.Billing.Preload.PrebillParityAmountRow>();
    public DbSet<LegalDesk.Modules.Billing.Preload.PrebillParityLineRow> PrebillParityLines => Set<LegalDesk.Modules.Billing.Preload.PrebillParityLineRow>();
    public DbSet<FixedFeeInstalment> Instalments => Set<FixedFeeInstalment>();
    public DbSet<BillingPeriod> BillingPeriods => Set<BillingPeriod>();
    public DbSet<CapLedgerEntry> CapLedger => Set<CapLedgerEntry>();
    public DbSet<Prebill> Prebills => Set<Prebill>();
    public DbSet<PrebillMatter> PrebillMatters => Set<PrebillMatter>();
    public DbSet<PrebillLine> PrebillLines => Set<PrebillLine>();
    public DbSet<PrebillDiscount> PrebillDiscounts => Set<PrebillDiscount>();
    public DbSet<PrebillPayorAmount> PrebillPayorAmounts => Set<PrebillPayorAmount>();
    public DbSet<PrebillPayorTotal> PrebillPayorTotals => Set<PrebillPayorTotal>();
    public DbSet<PrebillGroup> PrebillGroups => Set<PrebillGroup>();
    public DbSet<PrebillProfessionalTotal> PrebillProfessionalTotals => Set<PrebillProfessionalTotal>();
    public DbSet<PrebillExchangeRate> PrebillExchangeRates => Set<PrebillExchangeRate>();
    internal DbSet<StagedItem> StagedItems => Set<StagedItem>();
    public DbSet<PrebillTotalsRow> PrebillTotals => Set<PrebillTotalsRow>();
    public DbSet<PrebillReviewer> PrebillReviewers => Set<PrebillReviewer>();
    public DbSet<PrebillReviewRequest> PrebillReviewRequests => Set<PrebillReviewRequest>();
    public DbSet<PrebillEvent> PrebillEvents => Set<PrebillEvent>();
    public DbSet<PrebillInstruction> PrebillInstructions => Set<PrebillInstruction>();
    public DbSet<PrebillBatch> PrebillBatches => Set<PrebillBatch>();
    public DbSet<PrebillBatchUnit> PrebillBatchUnits => Set<PrebillBatchUnit>();
    public DbSet<PrebillArrangementClaim> PrebillArrangementClaims => Set<PrebillArrangementClaim>();
    public DbSet<Issuance> Issuances => Set<Issuance>();
    public DbSet<IssuanceAmount> IssuanceAmounts => Set<IssuanceAmount>();
    public DbSet<IssuanceDiscount> IssuanceDiscounts => Set<IssuanceDiscount>();
    public DbSet<IssuanceExchangeRate> IssuanceExchangeRates => Set<IssuanceExchangeRate>();
    public DbSet<DraftInvoice> DraftInvoices => Set<DraftInvoice>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<InvoiceEvent> InvoiceEvents => Set<InvoiceEvent>();
    public DbSet<IssueRequest> IssueRequests => Set<IssueRequest>();
    public DbSet<IssueRequestUnit> IssueRequestUnits => Set<IssueRequestUnit>();
    public DbSet<IntegrityFinding> IntegrityFindings => Set<IntegrityFinding>();
    public DbSet<IntegrityCheckRun> IntegrityCheckRuns => Set<IntegrityCheckRun>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // A Client's E-billing Profile (ADR-0037 §2). client_id references Legal's client and code_set_id Time & Expense's
        // ebilling_code_set: cross-module foreign keys written as SQL in the migration (ADR-0031).
        var ebilling = modelBuilder.Entity<EbillingProfile>();
        ebilling.ToTable(this.PortableTable("ebilling_profile"), t => t.HasAllowedValues<LedesFormat>(this, "ledes_format"));
        ebilling.HasKey(p => p.ClientId);
        ebilling.Property(p => p.ClientId).ValueGeneratedNever();
        ebilling.HasIndex(p => p.CodeSetId);
        ebilling.Property(p => p.Format).HasPortableName(this, "ledes_format").HasConversion<string>().HasMaxLength(20);
        ebilling.Property(p => p.CreatedBy).HasMaxLength(200);
        ebilling.Property(p => p.UpdatedBy).HasMaxLength(200);
        ebilling.Property(p => p.Version).IsConcurrencyToken();

        var feeType = modelBuilder.Entity<FeeType>();
        feeType.ToTable(this.PortableTable("fee_type"), t => t.HasAllowedValues<BillingMethod>(this, "method"));
        feeType.Property(t => t.Id).ValueGeneratedNever();
        feeType.Property(t => t.Code).HasMaxLength(FeeType.CodeMaxLength);
        feeType.HasIndex(t => t.Code).IsUnique();
        feeType.Property(t => t.Name).HasMaxLength(FeeType.NameMaxLength);
        feeType.Property(t => t.NameEn).HasMaxLength(FeeType.NameMaxLength);
        feeType.Property(t => t.NameEs).HasMaxLength(FeeType.NameMaxLength);
        feeType.Property(t => t.NameSearch).HasMaxLength(FeeType.NameMaxLength);
        feeType.HasIndex(t => t.NameSearch);
        feeType.Property(t => t.Method).HasConversion<string>().HasMaxLength(30);
        feeType.Property(t => t.CreatedBy).HasMaxLength(200);
        feeType.Property(t => t.UpdatedBy).HasMaxLength(200);
        feeType.Property(t => t.LegacySource).HasMaxLength(60);
        feeType.Property(t => t.LegacyId).HasMaxLength(100);
        feeType.HasIndex(t => new { t.LegacySource, t.LegacyId }).IsUnique(); // ADR-0016; native rows have both null
        feeType.Property(t => t.Version).IsConcurrencyToken();

        // Billing Arrangements (ADR-0045). client_id references Legal's client, and the Payors' person_id and address_id
        // Legal's person and person_address: cross-module foreign keys written as SQL in the migration (ADR-0031).
        var arrangement = modelBuilder.Entity<BillingArrangement>();
        arrangement.ToTable(this.PortableTable("billing_arrangement"), t =>
        {
            t.HasAllowedValues<ArrangementStatus>(this, "status");
            t.HasAllowedValues<CurrencyCheck>(this, "currency_check");
            t.HasAllowedValues<CurrencyCheck>(this, "cap_currency_check");
            t.HasAllowedValues<FixedFeeCorrection>(this, "fixed_correction");
            t.HasAllowedValues<InvoicePresentation>(this, "presentation");
            t.HasAllowedValues<AllowanceKind>(this, "excess_allowance_kind");
            t.HasAllowedValues<MinimumVariant>(this, "minimum_variant");
            t.HasAllowedValues<ExchangeRateDate>(this, "exchange_rate_date");
            t.HasRange(this, "minimum_discount_percent", 0.01m, 100m);
        });
        arrangement.Property(a => a.Id).ValueGeneratedNever();
        arrangement.Property(a => a.Code).HasMaxLength(20);
        arrangement.HasIndex(a => a.Code).IsUnique();
        arrangement.Property(a => a.Name).HasMaxLength(BillingArrangement.NameMaxLength);
        arrangement.Property(a => a.NameKey).HasMaxLength(BillingArrangement.NameMaxLength);
        arrangement.HasIndex(a => new { a.ClientId, a.NameKey }).IsUnique();
        arrangement.Property(a => a.NameSearch).HasMaxLength(BillingArrangement.NameMaxLength);
        arrangement.HasIndex(a => a.NameSearch); // PostgreSQL also has it in the "C" collation, for the list's order (ListKeysetIndexes)
        arrangement.HasOne<FeeType>().WithMany().HasForeignKey(a => a.FeeTypeId).OnDelete(DeleteBehavior.Restrict);
        arrangement.HasIndex(a => a.BillingOfficeId); // the list's filter; its key to Legal's office is raw SQL (ADR-0031, BillingOfficeSql)
        arrangement.Property(a => a.Currency).HasMaxLength(3);
        arrangement.Property(a => a.CurrencyCheck).HasConversion<string>().HasMaxLength(20).HasDefaultValue(CurrencyCheck.None).HasSentinel(CurrencyCheck.None);
        arrangement.Property(a => a.CapCurrencyCheck).HasConversion<string>().HasMaxLength(20).HasDefaultValue(CurrencyCheck.None).HasSentinel(CurrencyCheck.None);
        arrangement.Property(a => a.InvoiceLanguage).HasMaxLength(5);
        arrangement.Property(a => a.CoverLetterLanguage).HasMaxLength(5);
        arrangement.Property(a => a.Narrative).HasMaxLength(BillingArrangement.TextMaxLength);
        arrangement.Property(a => a.Notes).HasMaxLength(BillingArrangement.TextMaxLength);
        arrangement.Property(a => a.InactiveReason).HasMaxLength(2000);
        arrangement.Property(a => a.Status).HasConversion<string>().HasMaxLength(20);
        arrangement.HasIndex(a => a.Status); // the list's status tabs count by it
        arrangement.HasIndex(a => a.StatusMonth); // the list finds what the turn of the month left stale
        arrangement.HasIndex(a => a.ClientId);
        arrangement.Property(a => a.CreatedBy).HasMaxLength(200);
        arrangement.Property(a => a.UpdatedBy).HasMaxLength(200);
        arrangement.Property(a => a.LegacySource).HasMaxLength(60);
        arrangement.Property(a => a.LegacyId).HasMaxLength(100);
        arrangement.HasIndex(a => new { a.LegacySource, a.LegacyId }).IsUnique(); // ADR-0016; native rows have both null
        arrangement.Property(a => a.Version).IsConcurrencyToken();
        arrangement.JsonColumn(a => a.PaymentTermsJson, this, "payment_terms"); // invoices.md §3.5
        arrangement.Ignore(a => a.PaymentTerms);
        arrangement.OwnsMany(a => a.Payors, payor =>
        {
            payor.ToTable(this.PortableTable("billing_arrangement_payor"), t =>
            {
                t.HasRange(this, "share_percent", 0.01m, 100m);
                t.HasRange(this, "discount_override_percent", -99.99m, 100m);
                if (this.IsOracle())
                {
                    t.HasCheckConstraint("CK_BILLING_ARRANGEMENT_PAYOR_PAYMENT_TERMS_OVERRIDE", "PAYMENT_TERMS_OVERRIDE IS JSON");
                }
            });
            payor.WithOwner().HasForeignKey("ArrangementId");
            payor.HasKey(p => p.Id);
            payor.Property(p => p.Id).ValueGeneratedNever();
            payor.Property(p => p.Share).HasPrecision(5, 2).HasPortableName(this, "share_percent");
            payor.Property(p => p.PoNumber).HasMaxLength(ArrangementPayor.PoNumberMaxLength);
            // A Person pays an arrangement once: checked on save. Not unique in the database, because the migration keeps legacy
            // duplicates as they are, with a Data Issue, for the Tenant to fix (owner decision 2026-11-30: migration never merges).
            payor.HasIndex("ArrangementId", nameof(ArrangementPayor.PersonId));
            payor.HasIndex(p => p.PersonId);
            payor.HasIndex(p => p.AddressId);
            payor.Property(p => p.CurrencyOverride).HasMaxLength(3);
            payor.Property(p => p.InvoiceLanguageOverride).HasMaxLength(5);
            payor.Property(p => p.CoverLetterLanguageOverride).HasMaxLength(5);
            payor.Property(p => p.DiscountOverride).HasPrecision(5, 2).HasPortableName(this, "discount_override_percent");
            payor.Property(p => p.PaymentTermsOverrideJson).HasPortableName(this, "payment_terms_override").HasColumnType(this.IsOracle() ? "CLOB" : "jsonb");
            payor.Ignore(p => p.PaymentTermsOverride);
            // The Payor's own billing office (billing_office_override_id; invoices.md §3.3): its key to Legal's office is raw SQL (ADR-0031,
            // PayorBillingOfficeSql). No index: offices are never deleted, and nothing looks Payors up by office.

            // Invoice Contacts (ADR-0035 §7, spec §1.2). person_id references Legal's person, and email_id, address_id and
            // phone_id its contact points (never deleted, ADR-0035 §3): cross-module foreign keys written as SQL in the migration.
            payor.OwnsMany(p => p.Contacts, contact =>
            {
                contact.ToTable(this.PortableTable("billing_arrangement_payor_contact"));
                contact.WithOwner().HasForeignKey("PayorId").HasConstraintName(this.IsOracle() ? "FK_BILLING_ARRANGEMENT_PAYOR_CONTACT_PAYOR" : "fk_billing_arrangement_payor_contact_payor"); // within PostgreSQL's 63 characters
                contact.HasKey(c => c.Id);
                contact.Property(c => c.Id).ValueGeneratedNever();
                contact.HasIndex("PayorId", nameof(InvoiceContact.SortOrder));
                contact.HasIndex(c => c.PersonId); // merges and "used as Invoice Contact" look Persons up
                contact.HasIndex(c => c.EmailId);
                contact.HasIndex(c => c.AddressId);
                contact.HasIndex(c => c.PhoneId);
            });
            payor.Navigation(p => p.Contacts).HasField("_contacts");
        });
        arrangement.Navigation(a => a.Payors).HasField("_payors");
        arrangement.HasMany(a => a.Coverage).WithOne().HasForeignKey(c => c.ArrangementId).OnDelete(DeleteBehavior.Cascade);
        arrangement.Navigation(a => a.Coverage).HasField("_coverage");
        // Fixed-fee terms (spec §4.1), columns prefixed fixed_.
        arrangement.Ignore(a => a.FixedFee);
        arrangement.Property(a => a.FixedCurrency).HasMaxLength(3);
        arrangement.Property(a => a.FixedBaseValue).HasPrecision(18, 2);
        arrangement.Property(a => a.FixedCorrection).HasConversion<string>().HasMaxLength(20);
        arrangement.Property(a => a.FixedCorrectionIndex).HasMaxLength(20);
        arrangement.Property(a => a.FixedCorrectionRateFrom).HasMaxLength(10);
        arrangement.Property(a => a.ExchangeRateDate).HasConversion<string>().HasMaxLength(20).HasDefaultValue(ExchangeRateDate.IssueDate).HasSentinel(ExchangeRateDate.IssueDate);
        arrangement.Property(a => a.FixedCorrectionRateTo).HasMaxLength(10);
        arrangement.Property(a => a.FixedDescription).HasMaxLength(FixedFeeTerms.DescriptionMaxLength);

        // Misto, Valor mínimo and caps (billing-methods-m3.md §3.6), columns prefixed excess_, minimum_ and cap_.
        arrangement.Ignore(a => a.Excess);
        arrangement.Ignore(a => a.Minimum);
        arrangement.Ignore(a => a.Caps);
        arrangement.Ignore(a => a.CapRemaining);
        arrangement.Ignore(a => a.CurrencyUnconfirmed);
        arrangement.Property(a => a.ExcessAllowanceKind).HasConversion<string>().HasMaxLength(20);
        arrangement.Property(a => a.ExcessAllowanceValue).HasPrecision(18, 2);
        arrangement.Property(a => a.ExcessAllowanceHours).HasPrecision(9, 2);
        arrangement.Property(a => a.MinimumVariant).HasConversion<string>().HasMaxLength(20);
        arrangement.Property(a => a.MinimumDiscountPercent).HasPrecision(5, 2);
        arrangement.Property(a => a.MinimumAllowanceHours).HasPrecision(9, 2);
        arrangement.Property(a => a.CapCurrency).HasMaxLength(3);
        arrangement.Property(a => a.CapOverallAmount).HasPrecision(18, 2);
        arrangement.Property(a => a.CapOpeningConsumed).HasPrecision(18, 2);
        arrangement.Property(a => a.CapInvoiceAmount).HasPrecision(18, 2);
        arrangement.Property(a => a.CapReserved).HasPrecision(18, 2);
        arrangement.Property(a => a.CapLegacyConsumed).HasPrecision(18, 2);
        arrangement.Property(a => a.CarriedBalance).HasPrecision(18, 2);

        // Billing Stopped per Item Kind (spec billing-arrangements.md §4.4), columns prefixed stopped_.
        arrangement.Ignore(a => a.Stopped);
        arrangement.Ignore(a => a.AnyStopped);
        arrangement.Property(a => a.StoppedFeesReason).HasMaxLength(BillingStop.ReasonMaxLength);
        arrangement.Property(a => a.StoppedServicesReason).HasMaxLength(BillingStop.ReasonMaxLength);
        arrangement.Property(a => a.StoppedExpensesReason).HasMaxLength(BillingStop.ReasonMaxLength);
        arrangement.Property(a => a.StoppedSuccessFeesReason).HasMaxLength(BillingStop.ReasonMaxLength);

        // Excess and Minimum Periods (billing-methods-m3.md §3.6): one per arrangement, kind and first month.
        var period = modelBuilder.Entity<BillingPeriod>();
        period.ToTable(this.PortableTable("billing_period"), t =>
        {
            t.HasAllowedValues<BillingPeriodKind>(this, "kind");
            t.HasAllowedValues<BillingPeriodState>(this, "state");
        });
        period.Property(p => p.Id).ValueGeneratedNever();
        period.HasOne<BillingArrangement>().WithMany().HasForeignKey(p => p.ArrangementId).OnDelete(DeleteBehavior.Restrict);
        period.HasIndex(p => new { p.ArrangementId, p.Kind, p.FromMonth }).IsUnique()
            .HasDatabaseName(this.IsOracle() ? "UX_BILLING_PERIOD_FROM" : "ux_billing_period_from");
        period.HasIndex(p => p.PrebillId); // cancelling a Pre-bill reopens its periods
        period.Property(p => p.Kind).HasConversion<string>().HasMaxLength(20);
        period.Property(p => p.State).HasConversion<string>().HasMaxLength(20);
        period.Property(p => p.BilledAmount).HasPrecision(18, 2);
        period.Property(p => p.LegacySource).HasMaxLength(60);
        period.Property(p => p.LegacyId).HasMaxLength(100);
        period.HasIndex(p => new { p.LegacySource, p.LegacyId }).IsUnique(); // ADR-0016; native rows have both null

        // The Cap Ledger (glossary; billing-methods-m3.md §3.6): append-only.
        var ledger = modelBuilder.Entity<CapLedgerEntry>();
        ledger.ToTable(this.PortableTable("cap_ledger"), t => t.HasAllowedValues<CapLedgerKind>(this, "kind"));
        ledger.Property(e => e.Id).ValueGeneratedNever();
        ledger.HasOne<BillingArrangement>().WithMany().HasForeignKey(e => e.ArrangementId).OnDelete(DeleteBehavior.Restrict);
        ledger.HasIndex(e => new { e.ArrangementId, e.At, e.Id }) // the ledger page (keyset) and the nightly recompute
            .HasDatabaseName(this.IsOracle() ? "IX_CAP_LEDGER_ARRANGEMENT" : "ix_cap_ledger_arrangement");
        ledger.HasIndex(e => e.PrebillId); // cancellation finds what a Pre-bill moved
        ledger.Property(e => e.Kind).HasConversion<string>().HasMaxLength(20);
        ledger.Property(e => e.Amount).HasPrecision(18, 2);
        ledger.Property(e => e.Currency).HasMaxLength(3);
        ledger.Property(e => e.CreatedBy).HasMaxLength(200);
        ledger.Property(e => e.LegacySource).HasMaxLength(60);
        ledger.Property(e => e.LegacyId).HasMaxLength(100);
        ledger.HasIndex(e => new { e.LegacySource, e.LegacyId }).IsUnique();

        // Fixed-fee Instalments (glossary; spec §4.1, prebill-emission.md §4). matter_id references Legal's matter: a cross-module
        // foreign key written as SQL in the migration (ADR-0031).
        var instalment = modelBuilder.Entity<FixedFeeInstalment>();
        instalment.ToTable(this.PortableTable("fixed_fee_instalment"), t => t.HasAllowedValues<InstalmentStatus>(this, "status"));
        instalment.Property(i => i.Id).ValueGeneratedNever();
        instalment.HasOne<BillingArrangement>().WithMany().HasForeignKey(i => i.ArrangementId).OnDelete(DeleteBehavior.Restrict);
        instalment.HasIndex(i => new { i.ArrangementId, i.Status, i.DueDate }) // emission: an arrangement's pending ones due by a date
            .HasDatabaseName(this.IsOracle() ? "IX_FIXED_FEE_INSTALMENT_DUE" : "ix_fixed_fee_instalment_due");
        instalment.HasIndex(i => new { i.ArrangementId, i.DueDate, i.Number }) // the arrangement's list, keyset
            .HasDatabaseName(this.IsOracle() ? "IX_FIXED_FEE_INSTALMENT_LIST" : "ix_fixed_fee_instalment_list");
        instalment.HasIndex(i => i.MatterId);
        // The Pre-bill whose Invoices billed it (invoices.md §3.4 step 6); a cancel that releases it clears it (§3.7).
        instalment.HasOne<Prebill>().WithMany().HasForeignKey(i => i.BilledPrebillId).OnDelete(DeleteBehavior.Restrict);
        instalment.HasIndex(i => i.BilledPrebillId);
        instalment.HasIndex(i => new { i.ArrangementId, i.Number }).IsUnique() // one number per arrangement (the Pre-load numbers per arrangement)
            .HasDatabaseName(this.IsOracle() ? "UX_FIXED_FEE_INSTALMENT_NUMBER" : "ux_fixed_fee_instalment_number");
        instalment.Property(i => i.Number).HasPortableName(this, "instalment_number");
        instalment.Property(i => i.BaseValue).HasPrecision(18, 2);
        instalment.Property(i => i.CorrectedValue).HasPrecision(18, 2);
        instalment.Property(i => i.Currency).HasMaxLength(3);
        instalment.Property(i => i.Description).HasMaxLength(FixedFeeTerms.DescriptionMaxLength);
        instalment.Property(i => i.ReviewNote).HasMaxLength(FixedFeeInstalment.TextMaxLength);
        instalment.Property(i => i.Status).HasConversion<string>().HasMaxLength(20);
        instalment.Property(i => i.ApprovedBy).HasMaxLength(200);
        instalment.Property(i => i.CreatedBy).HasMaxLength(200);
        instalment.Property(i => i.UpdatedBy).HasMaxLength(200);
        instalment.Property(i => i.LegacySource).HasMaxLength(60);
        instalment.Property(i => i.LegacyId).HasMaxLength(100);
        instalment.Property(i => i.LegacyInvoiceKey).HasMaxLength(100);
        instalment.HasIndex(i => new { i.LegacySource, i.LegacyId }).IsUnique(); // ADR-0016; native rows have both null
        instalment.Property(i => i.Version).IsConcurrencyToken();
        instalment.Ignore(i => i.Locked);

        arrangement.Property(a => a.Presentation).HasConversion<string>().HasMaxLength(20);
        arrangement.Property(a => a.PresentedAsTitle).HasMaxLength(BillingArrangement.NameMaxLength);
        arrangement.HasMany(a => a.Discounts).WithOne().HasForeignKey(d => d.ArrangementId).OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName(this.IsOracle() ? "FK_BILLING_ARRANGEMENT_DISCOUNT_ARRANGEMENT" : "fk_billing_arrangement_discount_arrangement"); // within 63 characters
        arrangement.Navigation(a => a.Discounts).HasField("_discounts").AutoInclude();

        // An arrangement's discounts (spec §3): read with it, a handful each. matter_ids is a JSON array of covered Matters,
        // read in the application only (ADR-0026).
        var discount = modelBuilder.Entity<ArrangementDiscount>();
        discount.ToTable(this.PortableTable("billing_arrangement_discount"), t =>
        {
            t.HasAllowedValues<DiscountKind>(this, "kind");
            t.HasAllowedValues<DiscountBase>(this, "discount_base");
        });
        discount.Property(d => d.Id).ValueGeneratedNever();
        discount.HasIndex(d => new { d.ArrangementId, d.SortOrder });
        discount.Property(d => d.Label).HasMaxLength(ArrangementDiscount.LabelMaxLength);
        discount.Property(d => d.LabelEn).HasMaxLength(ArrangementDiscount.LabelMaxLength);
        discount.Property(d => d.LabelEs).HasMaxLength(ArrangementDiscount.LabelMaxLength);
        discount.Property(d => d.Kind).HasConversion<string>().HasMaxLength(20);
        discount.Property(d => d.Value).HasPrecision(18, 2).HasPortableName(this, "discount_value");
        discount.Property(d => d.Base).HasConversion<string>().HasMaxLength(20).HasPortableName(this, "discount_base");
        discount.JsonColumn(d => d.MatterIdsJson, this, "matter_ids");
        discount.Ignore(d => d.MatterIds);
        discount.Ignore(d => d.AppliesTo);

        // An arrangement's Pre-bill Reviewers (ADR-0060 §2.3; billing-arrangements.md §1.4): ≤ 10 each, read by arrangement at
        // generation and on its screen, and by Professional for Substituir revisor. The foreign keys to billing_arrangement and to
        // professional (Time & Expense, ADR-0051) are raw SQL in the migration.
        var arrangementReviewer = modelBuilder.Entity<ArrangementPrebillReviewer>();
        arrangementReviewer.ToTable(this.PortableTable("billing_arrangement_reviewer"), t => t.HasRange(this, "position", 0m, ArrangementPrebillReviewer.Limit - 1));
        arrangementReviewer.HasKey(r => new { r.ArrangementId, r.ProfessionalId });
        arrangementReviewer.HasIndex(r => r.ProfessionalId);
        arrangementReviewer.Property(r => r.AddedBy).HasMaxLength(200);
        arrangementReviewer.Property(r => r.LegacySource).HasMaxLength(64);
        arrangementReviewer.Property(r => r.LegacyId).HasMaxLength(64);

        var coverage = modelBuilder.Entity<BillingCoverage>();
        coverage.ToTable(this.PortableTable("billing_coverage"), t =>
        {
            t.HasAllowedValues<ItemKind>(this, "item_kind");
            t.HasRange(this, "matter_discount_percent", -99.99m, 100m);
        });
        coverage.Property(c => c.Id).ValueGeneratedNever();
        coverage.Property(c => c.ItemKind).HasConversion<string>().HasMaxLength(20);
        coverage.Property(c => c.CreatedBy).HasMaxLength(200);
        coverage.Property(c => c.MatterDiscountPercent).HasPrecision(5, 2);
        // Identical rows are refused by the database; overlapping months by the application (ADR-0045 §2, ADR-0026).
        coverage.HasIndex(c => new { c.MatterId, c.ItemKind, c.FromMonth }).IsUnique();

        var change = modelBuilder.Entity<ArrangementChange>();
        change.ToTable(this.PortableTable("billing_arrangement_change"), t => t.HasAllowedValues<ArrangementChangeKind>(this, "kind"));
        change.Property(c => c.Id).ValueGeneratedNever();
        change.HasOne<BillingArrangement>().WithMany().HasForeignKey(c => c.ArrangementId).OnDelete(DeleteBehavior.Cascade);
        change.HasIndex(c => new { c.ArrangementId, c.ChangedAt });
        change.Property(c => c.Kind).HasConversion<string>().HasMaxLength(30);
        change.Property(c => c.Reason).HasMaxLength(2000);
        change.Property(c => c.Detail).HasMaxLength(BillingArrangement.TextMaxLength);
        change.Property(c => c.ChangedBy).HasMaxLength(200);

        var issue = modelBuilder.Entity<BillingIssue>();
        issue.ToTable(this.PortableTable("billing_issue"), t =>
        {
            t.HasAllowedValues<BillingIssueState>(this, "state");
            t.HasAllowedValues<ItemKind>(this, "item_kind");
        });
        issue.Property(i => i.Id).ValueGeneratedNever();
        issue.Property(i => i.Code).HasMaxLength(60);
        issue.Property(i => i.ItemKind).HasConversion<string>().HasMaxLength(20);
        issue.Property(i => i.State).HasConversion<string>().HasMaxLength(20);
        issue.Property(i => i.OpenedBy).HasMaxLength(200);
        issue.Property(i => i.ClosedBy).HasMaxLength(200);
        issue.Property(i => i.DismissReason).HasMaxLength(BillingIssue.ReasonMaxLength);
        issue.Property(i => i.Detail).HasMaxLength(BillingIssue.DetailMaxLength);
        issue.HasIndex(i => new { i.Code, i.MatterId, i.ItemKind, i.Month }).IsUnique();
        issue.HasIndex(i => new { i.State, i.MatterId });

        // The list's order and tabs, and its filters (spec §13a, Volumes and performance). The batch is a plain id until Pre-bill
        // Batches exist (ADR-0047); the Client is another module's, checked by Legal when the Matter was saved.
        issue.HasOne<BillingArrangement>().WithMany().HasForeignKey(i => i.ArrangementId).OnDelete(DeleteBehavior.Restrict);
        issue.HasIndex(i => new { i.State, i.OpenedAt, i.Id });
        issue.HasIndex(i => new { i.OpenedAt, i.Id }); // the All tab
        issue.HasIndex(i => new { i.MatterId, i.OpenedAt, i.Id }); // one Matter's issues (its Billing card's link)
        issue.HasIndex(i => new { i.State, i.Code }); // the type chips
        issue.HasIndex(i => new { i.ClientId, i.State });
        issue.HasIndex(i => new { i.ArrangementId, i.State });
        issue.HasIndex(i => i.BatchId);
        issue.HasIndex(i => i.OpenedOn);

        var issueEvent = modelBuilder.Entity<BillingIssueEvent>();
        issueEvent.ToTable(this.PortableTable("billing_issue_event"), t => t.HasAllowedValues<BillingIssueEventKind>(this, "kind"));
        issueEvent.Property(e => e.Id).ValueGeneratedNever();
        issueEvent.HasOne<BillingIssue>().WithMany().HasForeignKey(e => e.IssueId).OnDelete(DeleteBehavior.Cascade);
        issueEvent.HasIndex(e => new { e.IssueId, e.At });
        issueEvent.Property(e => e.Kind).HasConversion<string>().HasMaxLength(20);
        issueEvent.Property(e => e.At).HasPortableName(this, "occurred_at"); // AT and BY are reserved on Oracle
        issueEvent.Property(e => e.By).HasMaxLength(200).HasPortableName(this, "changed_by");
        issueEvent.Property(e => e.Reason).HasMaxLength(BillingIssue.ReasonMaxLength);

        var request = modelBuilder.Entity<CoverageCheckRequest>();
        request.ToTable(this.PortableTable("billing_coverage_check_request"));
        request.Property(r => r.Id).ValueGeneratedNever();
        request.Property(r => r.RequestedBy).HasMaxLength(200);
        request.Property(r => r.Failure).HasMaxLength(2000);
        request.HasIndex(r => r.FinishedAt);

        // Rate Tables, Matter Rate Terms and Client default tables (ADR-0039; docs/specs/rates-and-valuation.md). The rates'
        // category_id references Time & Expense's category, the terms' matter_id Legal's matter and the default's client_id Legal's
        // client: cross-module foreign keys written as SQL in the migration (ADR-0031).
        var rateTable = modelBuilder.Entity<RateTable>();
        rateTable.ToTable(this.PortableTable("rate_table"), t => t.HasAllowedValues<CurrencyCheck>(this, "currency_check"));
        rateTable.Property(t => t.CurrencyCheck).HasConversion<string>().HasMaxLength(20).HasDefaultValue(CurrencyCheck.None).HasSentinel(CurrencyCheck.None);
        rateTable.Property(t => t.Id).ValueGeneratedNever();
        rateTable.Property(t => t.Code).HasMaxLength(RateTable.CodeMaxLength);
        rateTable.HasIndex(t => t.Code).IsUnique();
        rateTable.Property(t => t.Name).HasMaxLength(RateTable.NameMaxLength);
        rateTable.Property(t => t.NameSearch).HasMaxLength(RateTable.NameMaxLength);
        rateTable.HasIndex(t => t.NameSearch);
        rateTable.Property(t => t.Currency).HasMaxLength(3);
        rateTable.Property(t => t.CreatedBy).HasMaxLength(200);
        rateTable.Property(t => t.UpdatedBy).HasMaxLength(200);
        rateTable.Property(t => t.LegacySource).HasMaxLength(60);
        rateTable.Property(t => t.LegacyId).HasMaxLength(100);
        rateTable.HasIndex(t => new { t.LegacySource, t.LegacyId }).IsUnique(); // ADR-0016; native rows have both null
        rateTable.Property(t => t.Version).IsConcurrencyToken();
        rateTable.HasMany(t => t.Versions).WithOne().HasForeignKey(v => v.RateTableId).OnDelete(DeleteBehavior.Cascade);
        rateTable.Navigation(t => t.Versions).HasField("_versions");

        var rateVersion = modelBuilder.Entity<RateTableVersion>();
        rateVersion.ToTable(this.PortableTable("rate_table_version"));
        rateVersion.Property(v => v.Id).ValueGeneratedNever();
        rateVersion.HasIndex(v => new { v.RateTableId, v.EffectiveFrom }).IsUnique();
        rateVersion.OwnsMany(v => v.Rates, rate =>
        {
            rate.ToTable(this.PortableTable("rate_table_rate"), t => t.HasRange(this, "rate", 0m, RateTableService.MaxRate));
            rate.WithOwner().HasForeignKey("VersionId");
            rate.HasKey("VersionId", nameof(RateTableRate.CategoryId));
            rate.Property(r => r.Rate).HasPrecision(28, 10); // rates keep 10 decimal places (legacy values are never rounded silently)
            rate.HasIndex(r => r.CategoryId);
        });
        rateVersion.Navigation(v => v.Rates).HasField("_rates");

        var terms = modelBuilder.Entity<MatterRateTerms>();
        terms.ToTable(this.PortableTable("matter_rate_terms"), t => t.HasAllowedValues<HourlyTariff>(this, "hourly_tariff"));
        terms.Property(t => t.Id).ValueGeneratedNever();
        terms.HasIndex(t => new { t.MatterId, t.EffectiveFrom }).IsUnique();
        terms.HasIndex(t => t.RateTableId);
        terms.HasOne<RateTable>().WithMany().HasForeignKey(t => t.RateTableId).OnDelete(DeleteBehavior.Restrict);
        terms.Property(t => t.HourlyTariff).HasConversion<string>().HasMaxLength(20);
        terms.Property(t => t.TariffAmount).HasPrecision(28, 10);
        terms.Property(t => t.CreatedBy).HasMaxLength(200);
        terms.Property(t => t.UpdatedBy).HasMaxLength(200);
        terms.Property(t => t.LegacySource).HasMaxLength(60);
        terms.Property(t => t.LegacyId).HasMaxLength(100);
        terms.HasIndex(t => new { t.LegacySource, t.LegacyId }).IsUnique(); // ADR-0016; native rows have both null
        terms.Property(t => t.Version).IsConcurrencyToken();

        var clientDefault = modelBuilder.Entity<ClientRateDefault>();
        clientDefault.ToTable(this.PortableTable("client_rate_default"));
        clientDefault.HasKey(d => d.ClientId);
        clientDefault.Property(d => d.ClientId).ValueGeneratedNever();
        clientDefault.HasIndex(d => d.RateTableId);
        clientDefault.HasOne<RateTable>().WithMany().HasForeignKey(d => d.RateTableId).OnDelete(DeleteBehavior.Restrict);
        clientDefault.Property(d => d.UpdatedBy).HasMaxLength(200);
        clientDefault.Property(d => d.Version).IsConcurrencyToken();

        // A Client's own instalment lead days (prebill-emission.md §3.4 step 5): one row per Client that has them, read by emission by key.
        var leadDays = modelBuilder.Entity<ClientInstalmentLeadDays>();
        leadDays.ToTable(this.PortableTable("client_instalment_lead_days"), t =>
        {
            t.HasRange(this, "lead_days", 0, ClientInstalmentLeadDays.MaxDays);
            t.HasRange(this, "lead_days_foreign", 0, ClientInstalmentLeadDays.MaxDays);
        });
        leadDays.HasKey(d => d.ClientId);
        leadDays.Property(d => d.ClientId).ValueGeneratedNever();
        leadDays.Property(d => d.LegacySource).HasMaxLength(60);
        leadDays.Property(d => d.UpdatedBy).HasMaxLength(200);
        leadDays.Property(d => d.Version).IsConcurrencyToken();
        leadDays.Ignore(d => d.Empty);

        // A Client's default Payment Terms (invoices.md §3.5); client_id references Legal's client (raw SQL in the migration, ADR-0031).
        var clientTerms = modelBuilder.Entity<ClientPaymentTerms>();
        clientTerms.ToTable(this.PortableTable("client_payment_terms"), t =>
        {
            t.HasRange(this, "days_national", 0, Domain.PaymentTerms.MaxDays);
            t.HasRange(this, "days_foreign", 0, Domain.PaymentTerms.MaxDays);
        });
        clientTerms.HasKey(t => t.ClientId);
        clientTerms.Property(t => t.ClientId).ValueGeneratedNever();
        clientTerms.JsonColumn(t => t.TermsJson, this, "terms");
        clientTerms.Property(t => t.LegacySource).HasMaxLength(60);
        clientTerms.Property(t => t.UpdatedBy).HasMaxLength(200);
        clientTerms.Property(t => t.Version).IsConcurrencyToken();
        clientTerms.Ignore(t => t.Terms);
        clientTerms.Ignore(t => t.Empty);

        // Invoice Numbering Series (docs/specs/invoices.md §3.3). office_id references Legal's office (raw SQL in the migration, ADR-0031).
        var series = modelBuilder.Entity<InvoiceNumberingSeries>();
        series.ToTable(this.PortableTable("invoice_series"), t =>
        {
            t.HasAllowedValues<SeriesDocument>(this, "document");
            t.HasAllowedValues<SeriesKind>(this, "kind");
            t.HasRange(this, "first_number", 1, InvoiceNumberingSeries.MaxNumber);
            t.HasRange(this, "next_number", 1, InvoiceNumberingSeries.MaxNumber + 1);
        });
        series.Property(x => x.Id).ValueGeneratedNever();
        series.Property(x => x.Document).HasConversion<string>().HasMaxLength(20);
        series.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        series.Property(x => x.Prefix).HasMaxLength(InvoiceNumberingSeries.PrefixMaxLength);
        series.Property(x => x.LegacyKey).HasMaxLength(100);
        series.Property(x => x.CreatedBy).HasMaxLength(200);
        series.Property(x => x.UpdatedBy).HasMaxLength(200);
        series.Property(x => x.Version).IsConcurrencyToken();
        series.Ignore(x => x.MinimumNext);
        series.HasIndex(x => new { x.OfficeId, x.Document, x.Kind }).IsUnique();
        series.HasIndex(x => x.LegacyKey).IsUnique(); // ADR-0016; native series have none
        series.HasMany(x => x.Reserved).WithOne().HasForeignKey(r => r.SeriesId).OnDelete(DeleteBehavior.Cascade);
        series.Navigation(x => x.Reserved).UsePropertyAccessMode(PropertyAccessMode.Field);

        var reserved = modelBuilder.Entity<InvoiceSeriesReservedRange>();
        reserved.ToTable(this.PortableTable("invoice_series_reserved"), t => t.HasCheckConstraint(
            "CK_INVOICE_SERIES_RESERVED_RANGE", this.IsOracle() ? "RANGE_FROM <= RANGE_TO" : "range_from <= range_to"));
        reserved.Property(x => x.Id).ValueGeneratedNever();
        reserved.Property(x => x.From).HasPortableName(this, "range_from");
        reserved.Property(x => x.To).HasPortableName(this, "range_to");
        reserved.Property(x => x.Reason).HasMaxLength(InvoiceSeriesReservedRange.ReasonMaxLength);
        reserved.Property(x => x.LegacyKey).HasMaxLength(100);
        reserved.Property(x => x.CreatedBy).HasMaxLength(200);
        reserved.HasIndex(x => new { x.SeriesId, x.From });

        var seriesChange = modelBuilder.Entity<InvoiceSeriesChange>();
        seriesChange.ToTable(this.PortableTable("invoice_series_change"));
        seriesChange.Property(x => x.Id).ValueGeneratedNever();
        seriesChange.Property(x => x.ChangedBy).HasMaxLength(200);
        seriesChange.Property(x => x.Action).HasMaxLength(20);
        seriesChange.Property(x => x.Detail).HasMaxLength(2000);
        seriesChange.HasIndex(x => new { x.SeriesId, x.OccurredAt });

        // Rate Rules (ADR-0039). scope_id and target_id point to this module's tables or to other modules' (Client, Matter, Category,
        // Professional) depending on their kind, so they carry no foreign key; the service checks them on save.
        var rule = modelBuilder.Entity<RateRule>();
        rule.ToTable(this.PortableTable("rate_rule"), t =>
        {
            t.HasAllowedValues<RateScope>(this, "scope_kind");
            t.HasAllowedValues<RateTarget>(this, "target_kind");
            t.HasAllowedValues<RateAdjustment>(this, "adjustment");
            t.HasAllowedValues<RateCombine>(this, "combine");
        });
        rule.Property(r => r.Id).ValueGeneratedNever();
        rule.Property(r => r.ScopeKind).HasConversion<string>().HasMaxLength(20);
        rule.Property(r => r.TargetKind).HasConversion<string>().HasMaxLength(20);
        rule.Property(r => r.Adjustment).HasConversion<string>().HasMaxLength(30);
        rule.Property(r => r.Combine).HasConversion<string>().HasMaxLength(20);
        rule.Property(r => r.Amount).HasPrecision(28, 10);
        rule.Property(r => r.Percent).HasPrecision(28, 10);
        rule.Property(r => r.Currency).HasMaxLength(3);
        rule.Property(r => r.Note).HasMaxLength(RateRule.NoteMaxLength);
        rule.Property(r => r.CreatedBy).HasMaxLength(200);
        rule.Property(r => r.UpdatedBy).HasMaxLength(200);
        rule.Property(r => r.LegacySource).HasMaxLength(60);
        rule.Property(r => r.LegacyId).HasMaxLength(100);
        rule.Property(r => r.Version).IsConcurrencyToken();
        rule.HasIndex(r => new { r.ScopeKind, r.ScopeId, r.TargetKind, r.TargetId, r.StartMonth }); // overlap check and a scope's rules
        rule.HasIndex(r => new { r.TargetKind, r.TargetId }); // a Professional's or Category's rules
        rule.HasIndex(r => new { r.StartMonth, r.Id }); // the list's default order
        rule.HasIndex(r => new { r.LegacySource, r.LegacyId }).IsUnique(); // ADR-0016; native rows have both null

        // The valuation Parity Run (spec, "Valuation Parity Run"): one row per migrated Time Entry per run, the last two runs kept.
        // time_entry_id is Time & Expense's entry; no foreign key, so a run outlives an entry deleted after it.
        var parity = modelBuilder.Entity<LegalDesk.Modules.Billing.Preload.ValuationParityRow>();
        parity.ToTable(this.PortableTable("valuation_parity"));
        parity.Property(p => p.Id).ValueGeneratedNever();
        parity.Property(p => p.LegacyId).HasMaxLength(100);
        parity.Property(p => p.BillingStatus).HasMaxLength(20);
        parity.Property(p => p.Outcome).HasMaxLength(60);
        parity.Property(p => p.LegacyRate).HasPrecision(24, 10);
        parity.Property(p => p.LegacyValue).HasPrecision(24, 10);
        parity.Property(p => p.LegacyCurrency).HasMaxLength(10);
        parity.Property(p => p.Rate).HasPrecision(24, 10).HasPortableName(this, "rate_value");
        parity.Property(p => p.Value).HasPrecision(24, 10).HasPortableName(this, "entry_value");
        parity.Property(p => p.Currency).HasMaxLength(10);
        parity.Property(p => p.Problem).HasMaxLength(60);
        parity.Property(p => p.Month).HasPortableName(this, "entry_month");
        parity.HasIndex(p => new { p.RunId, p.Outcome });
        parity.HasIndex(p => p.TimeEntryId);
        parity.HasIndex(p => p.RunAt);
        parity.HasIndex(p => new { p.RunId, p.LegacyId }); // the Pre-bill Parity Run finds a page's entries by legacy id

        // The Pre-bill Parity Run (prebill-emission §7.1): units, their Matter and Payor amounts, and the lines that differ; the last
        // two runs kept. No foreign keys to Matters or entries: a run outlives them.
        var unit = modelBuilder.Entity<LegalDesk.Modules.Billing.Preload.PrebillParityUnitRow>();
        unit.ToTable(this.PortableTable("prebill_parity_unit"), t => t.HasAllowedValues<ParityUnitKind>(this, "kind"));
        unit.Property(u => u.Id).ValueGeneratedNever();
        unit.Property(u => u.UnitKey).HasMaxLength(100);
        unit.Property(u => u.Number).HasPortableName(this, "prebill_number");
        unit.Property(u => u.Kind).HasConversion<string>().HasMaxLength(10);
        unit.Property(u => u.Situation).HasMaxLength(10);
        unit.Property(u => u.Month).HasPortableName(this, "reference_month");
        unit.Property(u => u.ClientCode).HasMaxLength(50);
        unit.Property(u => u.Currency).HasMaxLength(10);
        unit.Property(u => u.Outcome).HasMaxLength(60);
        unit.Property(u => u.Reason).HasMaxLength(60);
        unit.Property(u => u.LegacyTotal).HasPrecision(19, 2);
        unit.Property(u => u.OurTotal).HasPrecision(19, 2);
        unit.HasIndex(u => new { u.RunId, u.Outcome, u.Number }); // counts per outcome and the flagged list's keyset
        unit.HasIndex(u => new { u.RunId, u.Kind, u.Currency }); // totals per currency
        unit.HasIndex(u => u.RunAt);

        var amount = modelBuilder.Entity<LegalDesk.Modules.Billing.Preload.PrebillParityAmountRow>();
        amount.ToTable(this.PortableTable("prebill_parity_amount"), t => t.HasAllowedValues<ParityLevel>(this, "amount_level")); // LEVEL is an Oracle pseudocolumn
        amount.Property(a => a.Id).ValueGeneratedNever();
        amount.Property(a => a.Level).HasPortableName(this, "amount_level").HasConversion<string>().HasMaxLength(10);
        amount.Property(a => a.LegacyKey).HasMaxLength(100);
        amount.Property(a => a.LegacyGross).HasPrecision(19, 2);
        amount.Property(a => a.OurGross).HasPrecision(19, 2);
        amount.Property(a => a.LegacyDiscounts).HasPrecision(19, 2);
        amount.Property(a => a.OurDiscounts).HasPrecision(19, 2);
        amount.HasIndex(a => a.UnitId);
        amount.HasIndex(a => a.RunId);

        var line = modelBuilder.Entity<LegalDesk.Modules.Billing.Preload.PrebillParityLineRow>();
        line.ToTable(this.PortableTable("prebill_parity_line"));
        line.Property(l => l.Id).ValueGeneratedNever();
        line.Property(l => l.LegacyId).HasMaxLength(100);
        line.Property(l => l.LegacyValue).HasPrecision(24, 10);
        line.Property(l => l.OurValue).HasPrecision(24, 10);
        line.Property(l => l.Outcome).HasMaxLength(60);
        line.HasIndex(l => l.UnitId);
        line.HasIndex(l => l.RunId);

        // Valuations of Time Entries (ADR-0041 §2). time_entry_id references Time & Expense's time_entry (ADR-0031), cascading: an
        // entry deleted takes its current valuation; the history outlives it (no foreign key).
        var check = modelBuilder.Entity<ValuationCheckRun>();
        check.ToTable(this.PortableTable("valuation_check_run"));
        check.Property(c => c.Id).ValueGeneratedNever();
        check.Property(c => c.Reason).HasMaxLength(ValuationCheckRun.ReasonMaxLength);
        check.Ignore(c => c.Clean);
        check.HasIndex(c => c.CheckedAt);

        var valuation = modelBuilder.Entity<TimeEntryValuation>();
        valuation.ToTable(this.PortableTable("time_entry_valuation"), t => t.HasAllowedValues<ValuationState>(this, "state"));
        valuation.HasKey(v => v.TimeEntryId);
        valuation.Property(v => v.Version).IsConcurrencyToken();
        valuation.Property(v => v.TimeEntryId).ValueGeneratedNever();
        valuation.Property(v => v.Rate).HasPrecision(24, 10).HasPortableName(this, "rate_value");
        valuation.Property(v => v.Value).HasPrecision(24, 10).HasPortableName(this, "entry_value");
        valuation.Property(v => v.Currency).HasMaxLength(10);
        valuation.Property(v => v.Trace).HasColumnType(this.IsOracle() ? "NCLOB" : "text"); // unbounded: a long chain of rules never fails a batch
        valuation.Property(v => v.Fingerprint).HasMaxLength(64);
        valuation.Property(v => v.EngineVersion).HasMaxLength(20);
        valuation.Property(v => v.Problem).HasMaxLength(60);
        valuation.Property(v => v.State).HasConversion<string>().HasMaxLength(20);
        valuation.Property(v => v.Cause).HasMaxLength(TimeEntryValuation.CauseMaxLength);
        valuation.HasIndex(v => new { v.State, v.EngineVersion }); // the Valuation check and an engine change

        var valuationChange = modelBuilder.Entity<TimeEntryValuationChange>();
        valuationChange.ToTable(this.PortableTable("time_entry_valuation_history"));
        valuationChange.Property(v => v.Id).ValueGeneratedNever();
        valuationChange.Property(v => v.Rate).HasPrecision(24, 10).HasPortableName(this, "rate_value");
        valuationChange.Property(v => v.Value).HasPrecision(24, 10).HasPortableName(this, "entry_value");
        valuationChange.Property(v => v.Currency).HasMaxLength(10);
        valuationChange.Property(v => v.Fingerprint).HasMaxLength(64);
        valuationChange.Property(v => v.Cause).HasMaxLength(TimeEntryValuation.CauseMaxLength);
        valuationChange.Property(v => v.NewCause).HasMaxLength(TimeEntryValuation.CauseMaxLength);
        valuationChange.HasIndex(v => new { v.TimeEntryId, v.SupersededAt });

        modelBuilder.MapOutbox(this); // the Messaging module owns the table (ADR-0041 §3)

        var rateChange = modelBuilder.Entity<RateChange>();
        rateChange.ToTable(this.PortableTable("rate_change"), t =>
        {
            t.HasAllowedValues<RateSubject>(this, "subject");
            t.HasAllowedValues<RateChangeKind>(this, "kind");
        });
        rateChange.Property(c => c.Id).ValueGeneratedNever();
        rateChange.Property(c => c.Subject).HasConversion<string>().HasMaxLength(30);
        rateChange.Property(c => c.Kind).HasConversion<string>().HasMaxLength(30);
        rateChange.Property(c => c.Month).HasPortableName(this, "change_month");
        rateChange.Property(c => c.Detail).HasMaxLength(RateChange.DetailMaxLength);
        rateChange.Property(c => c.ChangedBy).HasMaxLength(200);
        rateChange.HasIndex(c => new { c.Subject, c.SubjectId, c.ChangedAt });
        PrebillModel.Configure(modelBuilder, this);
        StagedItem.Configure(modelBuilder, this);
        PrebillInstructionModel.Configure(modelBuilder, this);
        InvoiceModel.Configure(modelBuilder, this);
        IntegrityModel.Configure(modelBuilder, this);

        var counter = modelBuilder.Entity<BillingCounter>();
        counter.ToTable(this.PortableTable("billing_counter"));
        counter.HasKey(c => c.Key);
        counter.Property(c => c.Key).HasMaxLength(100).HasPortableName(this, "counter_key");
        counter.Property(c => c.Value).HasPortableName(this, "counter_value");
    }

    /// <summary>
    /// After every save, the stored <see cref="BillingArrangement.Status"/> of the arrangements it touched (settings, Payors or
    /// coverage) is computed again for this month, in SQL (spec §2 rule 7).
    /// </summary>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        var touched = ChangeTracker.Entries<BillingArrangement>().Where(e => e.State is EntityState.Added or EntityState.Modified).Select(e => e.Entity.Id)
            .Concat(ChangeTracker.Entries<BillingCoverage>().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).Select(e => e.Entity.ArrangementId))
            .Distinct().ToList();
        if (!SuppressOutbox)
        {
            RateChangesOutbox.Publish(this, DateTimeOffset.UtcNow);
        }

        var saved = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        if (touched.Count > 0)
        {
            var clock = StatusClock;
            foreach (var chunk in touched.Chunk(500))
            {
                await RefreshStatusAsync(Arrangements.Where(a => chunk.Contains(a.Id)), Months.Start(clock()), force: true, cancellationToken);
            }
        }

        return saved;
    }

    /// <summary>Today in the Tenant's time zone; set by the module so saves can compute the status for the right month.</summary>
    internal Func<DateOnly> StatusClock { get; set; } = () => BillingClock.TodayIn(TimeProvider.System);

    /// <summary>
    /// Computes the status of these arrangements for <paramref name="month"/>, in three set-based updates; without
    /// <paramref name="force"/>, only those computed for another month (the month turned). Ready: active, coverage in force,
    /// Payor shares adding up to 100.00, a Fee Type whose method needs no terms the platform doesn't store yet.
    /// </summary>
    public async Task RefreshStatusAsync(IQueryable<BillingArrangement> arrangements, DateOnly month, bool force, CancellationToken cancellationToken)
    {
        var stale = force ? arrangements : arrangements.Where(a => a.StatusMonth != month);
        // The Tenant's Fee Types by method (a few dozen), read once: the conditions below are then plain IN lists per method, not a
        // subquery per arrangement with every method's terms in it, which Oracle evaluates poorly over 20,000 arrangements.
        var methods = await FeeTypes.AsNoTracking().Select(t => new { t.Id, t.Method }).ToListAsync(cancellationToken);
        List<Guid> Of(params BillingMethod[] wanted) => [.. methods.Where(t => wanted.Contains(t.Method)).Select(t => t.Id)];
        var noTerms = Of(BillingMethod.Hourly, BillingMethod.NoCharge);
        var overallCap = Of(BillingMethod.HourlyOverallCap);
        var invoiceCap = Of(BillingMethod.HourlyInvoiceCap);
        var instalments = Of(BillingMethod.FixedInstalments);
        var mixed = Of(BillingMethod.Mixed);
        var minimum = Of(BillingMethod.MinimumValue);
        // The same rules as BillingArrangementService.Missing, as SQL (billing-methods-m3.md §3.6 for caps, Misto and Valor mínimo).
        var ready = stale.Where(a => a.Active
            && a.FeeTypeId != null
            && a.BillingOfficeId != null
            && (noTerms.Contains(a.FeeTypeId.Value)
                || (overallCap.Contains(a.FeeTypeId.Value) && a.CapOverallAmount != null)
                || (invoiceCap.Contains(a.FeeTypeId.Value) && a.CapInvoiceAmount != null)
                || ((instalments.Contains(a.FeeTypeId.Value) || mixed.Contains(a.FeeTypeId.Value)) && a.FixedCurrency != null && a.FixedBaseValue != null
                    && a.FixedPeriodicityMonths != null && a.FixedReferenceStart != null && a.FixedReferenceEnd != null && a.FixedFirstDueDate != null
                    && (instalments.Contains(a.FeeTypeId.Value) || (a.ExcessFrequencyMonths != null
                        && ((a.ExcessAllowanceKind == AllowanceKind.Value && a.ExcessAllowanceValue != null)
                            || (a.ExcessAllowanceKind == AllowanceKind.Hours && a.ExcessAllowanceHours != null)))))
                || (minimum.Contains(a.FeeTypeId.Value) && a.FixedCurrency != null && a.FixedBaseValue != null && a.FixedPeriodicityMonths != null
                    && a.FixedReferenceStart != null
                    && (a.MinimumVariant == MinimumVariant.Plain
                        || (a.MinimumVariant == MinimumVariant.MinimumDiscount && a.MinimumDiscountPercent != null)
                        || (a.MinimumVariant == MinimumVariant.HourAllowance && a.MinimumAllowanceHours != null))))
            && a.Payors.Sum(p => p.Share) == 100m
            && Coverage.Any(c => c.ArrangementId == a.Id && c.FromMonth <= month && (c.ToMonth == null || c.ToMonth >= month)));
        if (force)
        {
            await stale.ExecuteUpdateAsync(s => s
                .SetProperty(a => a.Status, a => a.Active ? ArrangementStatus.Incomplete : ArrangementStatus.Inactive)
                .SetProperty(a => a.StatusMonth, month), cancellationToken);
            await ready.ExecuteUpdateAsync(s => s.SetProperty(a => a.Status, ArrangementStatus.Ready), cancellationToken);
            return;
        }

        // The month turned: ready ones first (they leave the stale set), then the rest.
        await ready.ExecuteUpdateAsync(s => s.SetProperty(a => a.Status, ArrangementStatus.Ready).SetProperty(a => a.StatusMonth, month), cancellationToken);
        await arrangements.Where(a => a.StatusMonth != month).ExecuteUpdateAsync(s => s
            .SetProperty(a => a.Status, a => a.Active ? ArrangementStatus.Incomplete : ArrangementStatus.Inactive)
            .SetProperty(a => a.StatusMonth, month), cancellationToken);
    }

    /// <summary>
    /// Creates a key's row at 0 if it is missing and never changes an existing one (the Cap Ledger check's lease row): PostgreSQL
    /// <c>ON CONFLICT DO NOTHING</c>, Oracle a <c>MERGE</c> that only inserts (ADR-0026).
    /// </summary>
    public async Task EnsureCounterAsync(string key, CancellationToken cancellationToken)
    {
        if (!this.IsOracle())
        {
            await Database.ExecuteSqlAsync(
                $"INSERT INTO billing_counter (counter_key, counter_value) VALUES ({key}, 0) ON CONFLICT (counter_key) DO NOTHING", cancellationToken);
            return;
        }

        try
        {
            await Database.ExecuteSqlAsync($"""
                MERGE INTO BILLING_COUNTER c USING (SELECT {key} AS K FROM DUAL) s ON (c.COUNTER_KEY = s.K)
                WHEN NOT MATCHED THEN INSERT (COUNTER_KEY, COUNTER_VALUE) VALUES (s.K, 0)
                """, cancellationToken);
        }
        catch (Oracle.ManagedDataAccess.Client.OracleException e) when (e.Number == 1)
        {
            // Two first MERGEs at once both insert; the loser's statement rolls back and the row is there, which is all we need.
        }
    }

    /// <summary>Reserves <paramref name="count"/> numbers for a key at once and returns the first (the Pre-load's batches).</summary>
    public async Task<long> NextRangeAsync(string key, int count, CancellationToken cancellationToken)
    {
        if (count <= 1)
        {
            return await NextAsync(key, cancellationToken);
        }

        // One increment, then move the counter on by the rest, under the same row lock.
        var first = await NextAsync(key, cancellationToken);
        await Counters.Where(c => c.Key == key).ExecuteUpdateAsync(s => s.SetProperty(c => c.Value, c => c.Value + (count - 1)), cancellationToken);
        return first;
    }

    /// <summary>
    /// Atomically returns the next number for a key (arrangement codes), and takes the key's row lock until the transaction ends:
    /// the coverage of one Matter is saved under its key, so two saves can't both pass the overlap check (ADR-0045 §2).
    /// </summary>
    public async Task<long> NextAsync(string key, CancellationToken cancellationToken)
    {
        if (!this.IsOracle())
        {
            return (await Database.SqlQuery<long>(
                $"INSERT INTO billing_counter (counter_key, counter_value) VALUES ({key}, 1) ON CONFLICT (counter_key) DO UPDATE SET counter_value = billing_counter.counter_value + 1 RETURNING counter_value AS \"Value\"")
                .ToListAsync(cancellationToken)).Single();
        }

        // Oracle: increment under a row lock, inserting the first value if the key is new (ADR-0026).
        var connection = Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await Database.OpenConnectionAsync(cancellationToken);
        }

        await using var command = connection.CreateCommand();
        if (command is Oracle.ManagedDataAccess.Client.OracleCommand oracle)
        {
            oracle.BindByName = true;
        }

        command.Transaction = Database.CurrentTransaction?.GetDbTransaction();
        command.CommandText = """
            BEGIN
              UPDATE BILLING_COUNTER SET COUNTER_VALUE = COUNTER_VALUE + 1 WHERE COUNTER_KEY = :k RETURNING COUNTER_VALUE INTO :v;
              IF SQL%ROWCOUNT = 0 THEN
                BEGIN
                  INSERT INTO BILLING_COUNTER (COUNTER_KEY, COUNTER_VALUE) VALUES (:k, 1);
                  :v := 1;
                EXCEPTION WHEN DUP_VAL_ON_INDEX THEN
                  UPDATE BILLING_COUNTER SET COUNTER_VALUE = COUNTER_VALUE + 1 WHERE COUNTER_KEY = :k RETURNING COUNTER_VALUE INTO :v;
                END;
              END IF;
            END;
            """;
        var keyParameter = command.CreateParameter();
        keyParameter.ParameterName = "k";
        keyParameter.Value = key;
        command.Parameters.Add(keyParameter);
        var valueParameter = command.CreateParameter();
        valueParameter.ParameterName = "v";
        valueParameter.DbType = System.Data.DbType.Int64;
        valueParameter.Direction = System.Data.ParameterDirection.Output;
        command.Parameters.Add(valueParameter);
        await command.ExecuteNonQueryAsync(cancellationToken);
        return Convert.ToInt64(valueParameter.Value, System.Globalization.CultureInfo.InvariantCulture);
    }
}

/// <summary>A per-Tenant sequence of the Billing module (arrangement codes), and the lock key of a Matter's coverage.</summary>
public sealed class BillingCounter
{
    public string Key { get; set; } = "";
    public long Value { get; set; }
}

/// <summary>The same model on Oracle; it exists so EF keeps the Oracle migrations apart (Infrastructure/Migrations/Oracle).</summary>
public sealed class OracleBillingDbContext(DbContextOptions options) : BillingDbContext(options);

/// <summary>Lets `dotnet ef` create the PostgreSQL context at design time.</summary>
public sealed class BillingDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<BillingDbContext>(BillingModule.Name);

/// <summary>Lets `dotnet ef` create the Oracle context at design time.</summary>
public sealed class OracleBillingDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<OracleBillingDbContext>(BillingModule.Name, DatabaseProvider.Oracle);
