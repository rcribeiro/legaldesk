using System.Text.Json.Nodes;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Platform.Messaging.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace LegalDesk.Modules.TimeExpense.Infrastructure;

/// <summary>
/// The TimeExpense module's tables inside one Tenant schema (ADR-0002).
/// Never call HasDefaultSchema here: the Tenant schema comes from the session (search_path / CURRENT_SCHEMA, ADR-0026).
/// </summary>
public class TimeExpenseDbContext(DbContextOptions options) : DbContext(options)
{
    /// <summary>
    /// The first key of Oracle's IX_TIME_ENTRY_DEFERRED (ProductiveTimeAndDeferral migration): a query must filter by this same
    /// expression for Oracle to use that function-based index (<c>PrebillItems.StageAsync</c>); a test reads the index's expression back
    /// from the data dictionary and compares, so the two can't drift apart.
    /// </summary>
    internal static string OracleDeferredMatter(string alias = "") => $"CASE WHEN {alias}DEFERRED_UNTIL IS NOT NULL THEN {alias}MATTER_ID END";

    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Professional> Professionals => Set<Professional>();
    public DbSet<StatusChange> StatusChanges => Set<StatusChange>();
    public DbSet<ActivityType> ActivityTypes => Set<ActivityType>();
    public DbSet<TimeEntry> TimeEntries => Set<TimeEntry>();
    public DbSet<CutoffUnlock> CutoffUnlocks => Set<CutoffUnlock>();
    public DbSet<ReclassificationWindow> ReclassificationWindows => Set<ReclassificationWindow>();
    public DbSet<TimeEntryCutoffUse> TimeEntryCutoffUses => Set<TimeEntryCutoffUse>();
    public DbSet<WorkGroup> WorkGroups => Set<WorkGroup>();
    public DbSet<WorkGroupChange> WorkGroupChanges => Set<WorkGroupChange>();
    public DbSet<FavoriteMatter> FavoriteMatters => Set<FavoriteMatter>();
    public DbSet<Domain.Timer> Timers => Set<Domain.Timer>();
    public DbSet<CopyRequestKey> CopyRequestKeys => Set<CopyRequestKey>();
    public DbSet<ScheduledVacation> ScheduledVacations => Set<ScheduledVacation>();
    public DbSet<ScheduledVacationDay> ScheduledVacationDays => Set<ScheduledVacationDay>();
    public DbSet<SharedEntry> SharedEntries => Set<SharedEntry>();
    public DbSet<MissingTimeNotice> MissingTimeNotices => Set<MissingTimeNotice>();
    public DbSet<NarrativeShortcut> NarrativeShortcuts => Set<NarrativeShortcut>();
    public DbSet<MatterReviewRoute> MatterReviewRoutes => Set<MatterReviewRoute>();
    public DbSet<RejectionReason> RejectionReasons => Set<RejectionReason>();
    public DbSet<TimeEntryRejectionReason> TimeEntryRejectionReasons => Set<TimeEntryRejectionReason>();
    public DbSet<TimeEntryApprovalChange> TimeEntryApprovalChanges => Set<TimeEntryApprovalChange>();
    public DbSet<EbillingCodeSet> EbillingCodeSets => Set<EbillingCodeSet>();
    public DbSet<EbillingCode> EbillingCodes => Set<EbillingCode>();
    public DbSet<ChoicesGeneration> ChoiceGenerations => Set<ChoicesGeneration>();
    public DbSet<PrebillItemSync> PrebillItemSyncs => Set<PrebillItemSync>();

    /// <summary>The Pre-load values migrated entries itself (Billing's Parity Run): it publishes no revaluation.</summary>
    internal bool SuppressOutbox { get; set; }

    /// <summary>The Time Entry fields a valuation reads (ADR-0041 §1, ADR-0053 §8); a change of any other publishes nothing.</summary>
    private static readonly string[] ValuedFields =
    [
        nameof(TimeEntry.BilledAsProfessionalId), nameof(TimeEntry.MatterId), nameof(TimeEntry.WorkedOn), nameof(TimeEntry.WorkedMinutes),
        nameof(TimeEntry.BillableMinutesSet), nameof(TimeEntry.Billable), nameof(TimeEntry.BillingStatus),
    ];

    /// <summary>
    /// Publishes a valuation change in the same transaction as every Time Entry or Professional Period change that can affect a value
    /// (ADR-0041 §3): Billing's worker revalues; the save never waits for it.
    /// </summary>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        PublishValuationChanges();
        PublishNameChanges();
        if (!ChangesChoices())
        {
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }

        // An Activity Type, a Professional or a period changed: the review choices' stamp moves in the same transaction.
        if (Database.CurrentTransaction is not null)
        {
            var saved = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
            await BumpChoicesGenerationAsync(cancellationToken);
            return saved;
        }

        await using var transaction = await Database.BeginTransactionAsync(cancellationToken);
        var count = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        await BumpChoicesGenerationAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return count;
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess) =>
        ChangesChoices()
            ? throw new InvalidOperationException("Save Activity Types and Professionals with SaveChangesAsync, which moves the choices generation.")
            : base.SaveChanges(acceptAllChangesOnSuccess);

    /// <summary>
    /// Moves the review choices' version stamp (<see cref="Domain.ChoicesGeneration"/>) by one, atomically: two concurrent changes
    /// always end with two different numbers. For changes made outside <see cref="SaveChangesAsync"/> (a bulk update, a Person rename).
    /// </summary>
    public Task<int> BumpChoicesGenerationAsync(CancellationToken ct) =>
        ChoiceGenerations.Where(g => g.Id == Domain.ChoicesGeneration.RowId).ExecuteUpdateAsync(s => s.SetProperty(g => g.Value, g => g.Value + 1), ct);

    private bool ChangesChoices()
    {
        ChangeTracker.DetectChanges();
        return ChangeTracker.Entries().Any(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted
            && e.Entity is ActivityType or Professional or ProfessionalPeriod);
    }

    /// <summary>
    /// A Professional whose name changed (display name, or moved to another Person): modules that mirror Professionals' names by record
    /// (Billing's Pre-bill sections, ux-v2 §11) refresh them, through the outbox, in the same transaction.
    /// </summary>
    private void PublishNameChanges()
    {
        if (SuppressOutbox)
        {
            return;
        }

        var renamed = ChangeTracker.Entries<Professional>()
            .Where(e => e.State == EntityState.Modified && (Changed(e.Property(p => p.DisplayName)) || Changed(e.Property(p => p.PersonId))))
            .Select(e => e.Entity.Id);
        var now = DateTimeOffset.UtcNow;
        foreach (var scope in OutboxIds.Scopes(ProfessionalRenamed.Professionals, renamed))
        {
            Outbox.Add(LegalDesk.Platform.Messaging.Contracts.OutboxMessage.Create(ProfessionalRenamed.Kind, scope, now));
        }

        static bool Changed<TValue>(Microsoft.EntityFrameworkCore.ChangeTracking.PropertyEntry<Professional, TValue> p) =>
            p.IsModified && !Equals(p.OriginalValue, p.CurrentValue);
    }

    private void PublishValuationChanges()
    {
        if (!SuppressOutbox)
        {
            ChangeTracker.DetectChanges();
            var entries = ChangeTracker.Entries<TimeEntry>()
                .Where(e => e.State is EntityState.Added or EntityState.Deleted
                    || e.State == EntityState.Modified && ValuedFields.Any(f => e.Property(f).IsModified))
                .Select(e => (e.Entity.Id, e.State == EntityState.Modified ? e.Property(x => x.MatterId).OriginalValue : e.Entity.MatterId, e.Entity.MatterId))
                .ToList();
            var professionals = ChangeTracker.Entries<ProfessionalPeriod>()
                .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
                .Select(e => e.Property("ProfessionalId").CurrentValue).OfType<Guid>().ToList();
            var now = DateTimeOffset.UtcNow;
            foreach (var scope in ValuationScope.ForEntries(entries)
                         .Concat(ValuationScope.Chunked(professionals, ids => new(Professionals: ids))))
            {
                Outbox.Add(LegalDesk.Platform.Messaging.Contracts.OutboxMessage.Create(ValuationScope.Kind, scope.ToJson(), now));
            }
        }
    }

    public DbSet<LegalDesk.Platform.Messaging.Contracts.OutboxMessage> Outbox => Set<LegalDesk.Platform.Messaging.Contracts.OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        LegalDesk.Platform.Messaging.Contracts.OutboxModel.MapOutbox(modelBuilder, this); // the Messaging module owns the table (ADR-0041 §3)

        // The item-status consumer's position per Pre-bill (invoices.md §3.4.1): one row each, read and locked by key.
        var sync = modelBuilder.Entity<PrebillItemSync>();
        sync.ToTable(this.PortableTable("prebill_item_sync"), t => t.HasCheckConstraint("CK_PREBILL_ITEM_SYNC_TARGET",
            $"{this.PortableTable("target")} IN ('billed', 'on-prebill', 'released')"));
        sync.HasKey(x => x.PrebillId);
        sync.Property(x => x.PrebillId).ValueGeneratedNever();
        sync.Property(x => x.Target).HasMaxLength(PrebillItemSync.TargetMaxLength);
        sync.Property(x => x.Generation).HasPortableName(this, "generation");

        var generation = modelBuilder.Entity<ChoicesGeneration>();
        generation.ToTable(this.PortableTable("choices_generation"));
        generation.HasKey(g => g.Id);
        generation.Property(g => g.Id).ValueGeneratedNever();
        generation.Property(g => g.Value).HasPortableName(this, "generation");

        var category = modelBuilder.Entity<Category>();
        category.ToTable(this.PortableTable("category"), t => t.HasRange(this, "daily_limit_minutes", 1m, TimeEntryRules.MinutesPerDay));
        category.Property(c => c.Id).ValueGeneratedNever();
        category.Property(c => c.Code).HasMaxLength(Category.CodeMaxLength);
        category.HasIndex(c => c.Code).IsUnique();
        category.Property(c => c.Name).HasMaxLength(Category.NameMaxLength);
        category.Property(c => c.CreatedBy).HasMaxLength(200);
        category.Property(c => c.UpdatedBy).HasMaxLength(200);
        category.Property(c => c.LegacySource).HasMaxLength(60);
        category.Property(c => c.LegacyId).HasMaxLength(100);
        category.HasIndex(c => new { c.LegacySource, c.LegacyId }).IsUnique(); // ADR-0016; native rows have both null
        category.Property(c => c.Version).IsConcurrencyToken();

        var professional = modelBuilder.Entity<Professional>();
        professional.ToTable(this.PortableTable("professional"), t => t.HasAllowedValues<ProfessionalStatus>(this, "status"));
        professional.Property(p => p.Id).ValueGeneratedNever();
        // person_id references Legal's person: a cross-module foreign key written as SQL in the migration (ADR-0031).
        professional.HasIndex(p => p.PersonId); // not unique: migrated or merged duplicates stay, each with a Data Issue (ADR-0033)
        professional.Property(p => p.Initials).HasMaxLength(Professional.InitialsMaxLength);
        professional.HasIndex(p => p.Initials).IsUnique();
        professional.Property(p => p.DisplayName).HasMaxLength(Professional.DisplayNameMaxLength);
        professional.Property(p => p.BarNumber).HasMaxLength(Professional.BarNumberMaxLength);
        professional.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);
        professional.Property(p => p.Login).HasMaxLength(Professional.LoginMaxLength);
        professional.HasIndex(p => p.Login).IsUnique(); // unique when present; NULLs never collide on PostgreSQL or Oracle
        professional.Property(p => p.Notes).HasMaxLength(10_000);
        professional.Property(p => p.CreatedBy).HasMaxLength(200);
        professional.Property(p => p.UpdatedBy).HasMaxLength(200);
        professional.Property(p => p.LegacySource).HasMaxLength(60);
        professional.Property(p => p.LegacyId).HasMaxLength(100);
        professional.HasIndex(p => new { p.LegacySource, p.LegacyId }).IsUnique(); // ADR-0016; native rows have both null
        professional.Property(p => p.Version).IsConcurrencyToken();
        professional.JsonColumn(p => p.CustomFields, this, "custom_fields").HasConversion(
            v => v.ToJsonString(null),
            s => (JsonNode.Parse(s, null, default) as JsonObject) ?? new JsonObject(),
            new ValueComparer<JsonObject>((a, b) => a!.ToJsonString(null) == b!.ToJsonString(null), v => v.ToJsonString(null).GetHashCode(StringComparison.Ordinal), v => v.DeepClone().AsObject()));
        professional.OwnsMany(p => p.Periods, period =>
        {
            period.ToTable(this.PortableTable("professional_period"), t => t.HasRange(this, "daily_hours", 0m, 24m));
            period.WithOwner().HasForeignKey("ProfessionalId");
            period.HasKey(p => p.Id);
            period.Property(p => p.Id).ValueGeneratedNever();
            period.Property(p => p.DailyHours).HasPrecision(4, 2);
            period.HasOne<Category>().WithMany().HasForeignKey(p => p.CategoryId).OnDelete(DeleteBehavior.Restrict);
            period.HasIndex("ProfessionalId", nameof(ProfessionalPeriod.StartsOn)).IsUnique(); // one period per month start
            period.Ignore(p => p.Values);
            // Legal's Office and Practice Group (Reference Lists): foreign keys in the migration PeriodOfficeAndPracticeGroup (ADR-0031).
            period.HasIndex(p => p.OfficeId);
            period.HasIndex(p => p.PracticeGroupId);
        });
        professional.Navigation(p => p.Periods).HasField("_periods");

        var change = modelBuilder.Entity<StatusChange>();
        change.ToTable(this.PortableTable("professional_status_change"), t => t.HasAllowedValues<StatusChangeKind>(this, "kind"));
        change.Property(c => c.Id).ValueGeneratedNever();
        change.HasOne<Professional>().WithMany().HasForeignKey(c => c.ProfessionalId).OnDelete(DeleteBehavior.Restrict);
        change.HasIndex(c => new { c.ProfessionalId, c.ChangedAt });
        change.Property(c => c.Kind).HasConversion<string>().HasMaxLength(40);
        change.Property(c => c.Reason).HasMaxLength(2000);
        change.Property(c => c.ChangedBy).HasMaxLength(200);

        var activityType = modelBuilder.Entity<ActivityType>();
        activityType.ToTable(this.PortableTable("activity_type"));
        activityType.Property(a => a.Id).ValueGeneratedNever();
        activityType.Property(a => a.NameSearch).HasMaxLength(ActivityType.NameMaxLength); // search key (ListText.SearchKey)
        activityType.Property(a => a.Name).HasMaxLength(ActivityType.NameMaxLength); // unique in the app only: legacy duplicates are kept
        activityType.Property(a => a.DefaultNarrative).HasMaxLength(ActivityType.DefaultNarrativeMaxLength);
        activityType.Property(a => a.CreatedBy).HasMaxLength(200);
        activityType.Property(a => a.UpdatedBy).HasMaxLength(200);
        activityType.Property(a => a.LegacySource).HasMaxLength(60);
        activityType.Property(a => a.LegacyId).HasMaxLength(100);
        activityType.HasIndex(a => new { a.LegacySource, a.LegacyId }).IsUnique(); // ADR-0016; native rows have both null
        activityType.Property(a => a.Version).IsConcurrencyToken();

        var entry = modelBuilder.Entity<TimeEntry>();
        entry.ToTable(this.PortableTable("time_entry"), t =>
        {
            t.HasAllowedValues<BillingStatus>(this, "billing_status");
            t.HasAllowedValues<ApprovalStatus>(this, "approval_status");
            t.HasAllowedValues<BillingReviewStatus>(this, "billing_review_status");
            t.HasRange(this, "duration_minutes", 0m, TimeEntryRules.MinutesPerDay);
            t.HasRange(this, "billable_minutes", 0m, TimeEntryRules.MinutesPerDay); // null follows the Worked Time (ADR-0053 §1)
            t.HasRange(this, "productive_minutes", 0m, TimeEntryRules.MinutesPerDay); // null follows the Worked Time (prebill-review.md §3.11)
        });
        entry.Property(e => e.Id).ValueGeneratedNever();
        entry.HasOne<Professional>().WithMany().HasForeignKey(e => e.ProfessionalId).OnDelete(DeleteBehavior.Restrict);
        entry.HasOne<Professional>().WithMany().HasForeignKey(e => e.BilledAsProfessionalId).OnDelete(DeleteBehavior.Restrict);
        entry.HasOne<ActivityType>().WithMany().HasForeignKey(e => e.ActivityTypeId).OnDelete(DeleteBehavior.Restrict);
        // matter_id references Legal's matter: a cross-module foreign key written as SQL in the migration (ADR-0031).
        entry.HasIndex(e => new { e.ProfessionalId, e.WorkedOn }); // the timesheet and the 24-hour check
        entry.HasIndex(e => new { e.MatterId, e.WorkedOn });
        entry.HasIndex(e => new { e.BilledAsProfessionalId, e.WorkedOn }); // revaluation: time billed as a Professional (ADR-0041 consequences)
        entry.HasIndex(e => new { e.CreatedBy, e.WorkedOn }); // what a User recorded for others (record-for-others scope, ADR-0036 §11)
        // Unbilled time (Home Dashboard time.unbilled): its filters, then the Matter and the minutes it sums (Billable Time is
        // COALESCE(billable_minutes, duration_minutes), ADR-0053 §1), so the query reads the index only.
        entry.HasIndex(e => new { e.BillingStatus, e.Billable, e.OnPreBill, e.MatterId, e.WorkedMinutes, e.BillableMinutesSet });
        entry.HasIndex(e => new { e.WorkedOn, e.CreatedAt }); // everyone's time (Tenant Admins), newest first: the list's default sort (docs/ux/list-parity.md)
        // Time Approval's review list for approve-any: one status in a period, newest first, by keyset (docs/specs/timesheet-policies.md).
        entry.HasIndex(e => new { e.ApprovalStatus, e.WorkedOn, e.CreatedAt, e.Id });
        // Its "Com resposta" filter and count: Pending entries resubmitted with a response, in a period, newest first.
        entry.HasIndex(e => new { e.HasApprovalResponse, e.WorkedOn, e.CreatedAt, e.Id });
        entry.Property(e => e.ApprovalStatus).HasConversion<string>().HasMaxLength(10); // existing rows become Pending in the migration
        entry.Property(e => e.ApprovedBy).HasMaxLength(200);
        entry.Property(e => e.RejectedBy).HasMaxLength(200);
        entry.Property(e => e.RejectionNote).HasMaxLength(TimeEntryApprovalChange.TextMaxLength);
        entry.Property(e => e.ApprovalResponse).HasMaxLength(TimeEntryApprovalChange.TextMaxLength);
        entry.Ignore(e => e.Approved);
        // Billing Review (ADR-0053 §2): Revisão por caso's level 2 reads one Matter's entries of one state, newest first, by keyset.
        entry.Property(e => e.BillingReviewStatus).HasConversion<string>().HasMaxLength(10).HasDefaultValue(BillingReviewStatus.Pending);
        entry.Property(e => e.BillingReviewedBy).HasMaxLength(200);
        entry.Ignore(e => e.BillingReviewed);
        entry.HasIndex(e => new { e.MatterId, e.BillingReviewStatus, e.WorkedOn, e.CreatedAt, e.Id });
        entry.Property(e => e.FixedFeeReviewed).HasPortableName(this, "reviewed"); // released name (LegalDesk 12 REVISAO_FATURAMENTO)
        entry.Property(e => e.WorkedMinutes).HasPortableName(this, "duration_minutes"); // released name; Worked Time
        entry.Property(e => e.BillableMinutesSet).HasPortableName(this, "billable_minutes");
        entry.Ignore(e => e.BillableMinutes);
        entry.Property(e => e.ProductiveMinutesSet).HasPortableName(this, "productive_minutes");
        entry.Ignore(e => e.ProductiveMinutes);
        entry.Property(e => e.DeferredUntil).HasPortableName(this, "deferred_until"); // prebill-review.md §3.6; nullable, no backfill
        // The deferred entries of a unit's Matters before the batch period (prebill-review.md §4, set-based emission), as small as the
        // deferred entries: partial on PostgreSQL. On Oracle (no partial indexes) the ProductiveTimeAndDeferral migration creates
        // IX_TIME_ENTRY_DEFERRED as a function-based index on (CASE WHEN DEFERRED_UNTIL IS NOT NULL THEN MATTER_ID END,
        // DEFERRED_UNTIL): both keys are null on every other row, so Oracle leaves them out. The emission query must filter by that
        // same CASE expression to use it.
        if (!this.IsOracle())
        {
            entry.HasIndex(e => new { e.MatterId, e.DeferredUntil }).HasFilter("deferred_until IS NOT NULL");
        }
        entry.Property(e => e.Narrative).HasMaxLength(TimeEntry.NarrativeMaxLength);
        entry.Property(e => e.NarrativeSearch).HasMaxLength(TimeEntry.NarrativeMaxLength); // search key (ListText.SearchKey)
        entry.Property(e => e.Note).HasMaxLength(TimeEntry.NoteMaxLength);
        entry.Property(e => e.BillingStatus).HasConversion<string>().HasMaxLength(20);
        entry.Ignore(e => e.Locked);
        // E-billing codes copied as text (ADR-0037 §4): no foreign key to ebilling_code, so a set's changes never touch them.
        entry.Ignore(e => e.Ebilling);
        entry.Property(e => e.EbillingCodeSet).HasMaxLength(EbillingCodeSet.KeyMaxLength);
        entry.Property(e => e.EbillingPhase).HasMaxLength(EbillingCode.CodeMaxLength);
        entry.Property(e => e.EbillingTask).HasMaxLength(EbillingCode.CodeMaxLength);
        entry.Property(e => e.EbillingActivity).HasMaxLength(EbillingCode.CodeMaxLength);
        entry.Property(e => e.CreatedBy).HasMaxLength(200);
        entry.Property(e => e.UpdatedBy).HasMaxLength(200);
        entry.Property(e => e.LegacySource).HasMaxLength(60);
        entry.Property(e => e.LegacyId).HasMaxLength(100);
        entry.HasIndex(e => new { e.LegacySource, e.LegacyId }).IsUnique(); // ADR-0016; native rows have both null
        entry.Property(e => e.LegacyFingerprint).HasMaxLength(TimeEntry.LegacyFingerprintLength);
        entry.Property(e => e.Version).IsConcurrencyToken();

        // Time Approval (ADR-0042 §5): Rejection Reasons, the current reasons of an entry, and its approval history.
        var reason = modelBuilder.Entity<RejectionReason>();
        reason.ToTable(this.PortableTable("rejection_reason"));
        reason.Property(r => r.Id).ValueGeneratedNever();
        reason.Property(r => r.Name).HasMaxLength(RejectionReason.NameMaxLength); // unique ignoring case in the app only: legacy names are kept
        reason.Property(r => r.NameSearch).HasMaxLength(RejectionReason.NameMaxLength);
        reason.Property(r => r.CreatedBy).HasMaxLength(200);
        reason.Property(r => r.UpdatedBy).HasMaxLength(200);
        reason.Property(r => r.LegacySource).HasMaxLength(60);
        reason.Property(r => r.LegacyId).HasMaxLength(100);
        reason.HasIndex(r => new { r.LegacySource, r.LegacyId }).IsUnique(); // ADR-0016; native rows have both null
        reason.Property(r => r.Version).IsConcurrencyToken();

        var entryReason = modelBuilder.Entity<TimeEntryRejectionReason>();
        entryReason.ToTable(this.PortableTable("time_entry_rejection_reason"));
        entryReason.HasKey(r => new { r.TimeEntryId, r.RejectionReasonId });
        entryReason.HasOne<TimeEntry>().WithMany().HasForeignKey(r => r.TimeEntryId).OnDelete(DeleteBehavior.Cascade); // deleting an entry is physical
        entryReason.HasOne<RejectionReason>().WithMany().HasForeignKey(r => r.RejectionReasonId).OnDelete(DeleteBehavior.Restrict);
        entryReason.HasIndex(r => r.RejectionReasonId);

        var approvalChange = modelBuilder.Entity<TimeEntryApprovalChange>();
        approvalChange.ToTable(this.PortableTable("time_entry_approval_history"), t => t.HasAllowedValues<ApprovalStatus>(this, "status"));
        approvalChange.Property(c => c.Id).ValueGeneratedNever();
        approvalChange.HasIndex(c => new { c.TimeEntryId, c.ChangedAt }); // no foreign key: the history outlives a deleted entry
        approvalChange.Property(c => c.Action).HasMaxLength(32);
        approvalChange.Property(c => c.Status).HasConversion<string>().HasMaxLength(10);
        approvalChange.Property(c => c.Reasons).HasMaxLength(TimeEntryApprovalChange.TextMaxLength);
        approvalChange.Property(c => c.Text).HasPortableName(this, "change_text").HasMaxLength(TimeEntryApprovalChange.TextMaxLength);
        approvalChange.Property(c => c.ChangedBy).HasMaxLength(200);
        approvalChange.ToTable(t => t.HasAllowedValues<ReviewKind>(this, "kind"));
        approvalChange.Property(c => c.Kind).HasConversion<string>().HasMaxLength(10).HasDefaultValue(ReviewKind.Quality);
        approvalChange.JsonColumn(c => c.Changes, this, "changes");
        // A Pre-bill act's rows by its request key, for its undo (prebill-review.md §3.8.7, §3.16): partial on PostgreSQL; on Oracle a
        // plain index, which leaves the null keys of every other row out anyway.
        approvalChange.Property(c => c.RequestKey).HasMaxLength(TimeEntryApprovalChange.RequestKeyMaxLength);
        var byKey = approvalChange.HasIndex(c => c.RequestKey);
        if (!this.IsOracle())
        {
            byKey.HasFilter("request_key IS NOT NULL");
        }

        // The Matter picker's Favoritos (docs/specs/matter-search.md); matter_id references Legal's matter (SQL in the migration).
        // The Matter review route (ADR-0053 §3): matter_id's foreign key to Legal's matter is SQL in the migration (ADR-0031);
        // client_id is a copy of the Matter's Client for the list's filter, without a foreign key (the read model is rebuilt from Legal).
        var route = modelBuilder.Entity<MatterReviewRoute>();
        route.ToTable(this.PortableTable("matter_review_route"), t => t.HasAllowedValues<LegalDesk.Modules.Legal.Contracts.MatterReviewRole>(this, "role"));
        route.HasKey(r => new { r.ProfessionalId, r.MatterId, r.Role });
        route.HasOne<Professional>().WithMany().HasForeignKey(r => r.ProfessionalId).OnDelete(DeleteBehavior.Restrict);
        route.Property(r => r.Role).HasConversion<string>().HasMaxLength(20);
        route.Property(r => r.MatterCode).HasMaxLength(120); // Legal's MatterCodeFormat.MaxCodeLength
        route.HasIndex(r => new { r.ProfessionalId, r.MatterCode, r.MatterId }); // level 1 of Revisão por caso, keyset by code (Spec §4)
        route.HasIndex(r => r.MatterId); // a Matter's rewrite and the entries' join

        var favorite = modelBuilder.Entity<FavoriteMatter>();
        favorite.ToTable(this.PortableTable("favorite_matter"));
        favorite.HasKey(f => new { f.ProfessionalId, f.MatterId });
        favorite.HasOne<Professional>().WithMany().HasForeignKey(f => f.ProfessionalId).OnDelete(DeleteBehavior.Restrict);
        favorite.HasIndex(f => f.MatterId);
        favorite.Property(f => f.LegacySource).HasMaxLength(60);
        favorite.Property(f => f.LegacyId).HasMaxLength(100);
        favorite.HasIndex(f => new { f.LegacySource, f.LegacyId }).IsUnique(); // ADR-0016; native rows have both null

        // Timers (docs/specs/timesheet-productivity.md §3.1): the owner's list, and one running Timer per owner.
        var timer = modelBuilder.Entity<Domain.Timer>();
        timer.ToTable(this.PortableTable("timer"), t => t.HasRange(this, "elapsed_seconds", 0m, Domain.Timer.MaxSeconds));
        timer.Property(t => t.Id).ValueGeneratedNever();
        timer.Property(t => t.Owner).HasMaxLength(200);
        timer.Property(t => t.RunningOwner).HasMaxLength(200);
        timer.HasIndex(t => t.Owner);
        timer.HasIndex(t => t.RunningOwner).IsUnique(); // NULLs never collide on PostgreSQL or Oracle: only running Timers count
        timer.HasOne<Professional>().WithMany().HasForeignKey(t => t.ProfessionalId).OnDelete(DeleteBehavior.Restrict);
        timer.HasOne<ActivityType>().WithMany().HasForeignKey(t => t.ActivityTypeId).OnDelete(DeleteBehavior.Restrict);
        // matter_id references Legal's matter: a cross-module foreign key written as SQL in the migration (ADR-0031).
        timer.Property(t => t.Narrative).HasMaxLength(TimeEntry.NarrativeMaxLength);
        timer.Property(t => t.Note).HasMaxLength(TimeEntry.NoteMaxLength);
        timer.Property(t => t.Title).HasMaxLength(Domain.Timer.TitleMaxLength);
        timer.Property(t => t.LegacySource).HasMaxLength(60);
        timer.Property(t => t.LegacyId).HasMaxLength(100);
        timer.HasIndex(t => new { t.LegacySource, t.LegacyId }).IsUnique(); // ADR-0016; native rows have both null
        timer.Property(t => t.Version).IsConcurrencyToken();
        timer.Ignore(t => t.Running);

        // A batch copy's Idempotency-Key per saved copy (docs/specs/timesheet-productivity.md §3.2): looked up by key, purged by age.
        var copyKey = modelBuilder.Entity<CopyRequestKey>();
        copyKey.ToTable(this.PortableTable("copy_request_key"));
        copyKey.HasKey(k => k.Key);
        copyKey.Property(k => k.Key).HasMaxLength(64);
        copyKey.HasIndex(k => k.CreatedAt);

        // Scheduled Vacations (docs/specs/timesheet-productivity.md §3.9); their entries point back (no foreign key: a deleted
        // entry or a canceled vacation leaves the other as it is).
        var vacation = modelBuilder.Entity<ScheduledVacation>();
        vacation.ToTable(this.PortableTable("scheduled_vacation"), t => t.HasRange(this, "daily_minutes", 1m, TimeEntryRules.MinutesPerDay));
        vacation.Property(v => v.Id).ValueGeneratedNever();
        vacation.HasOne<Professional>().WithMany().HasForeignKey(v => v.ProfessionalId).OnDelete(DeleteBehavior.Restrict);
        vacation.HasOne<ActivityType>().WithMany().HasForeignKey(v => v.ActivityTypeId).OnDelete(DeleteBehavior.Restrict);
        // matter_id references Legal's matter: a cross-module foreign key written as SQL in the migration (ADR-0031).
        vacation.Property(v => v.From).HasPortableName(this, "from_day");
        vacation.Property(v => v.To).HasPortableName(this, "to_day");
        vacation.Property(v => v.Narrative).HasMaxLength(TimeEntry.NarrativeMaxLength);
        vacation.Property(v => v.Note).HasMaxLength(ScheduledVacation.NoteMaxLength);
        vacation.Property(v => v.CreatedBy).HasMaxLength(200);
        vacation.Property(v => v.UpdatedBy).HasMaxLength(200);
        vacation.HasIndex(v => new { v.ProfessionalId, v.From });
        vacation.Property(v => v.LegacySource).HasMaxLength(60);
        vacation.Property(v => v.LegacyId).HasMaxLength(100);
        vacation.HasIndex(v => new { v.LegacySource, v.LegacyId }).IsUnique(); // ADR-0016; native rows have both null
        vacation.Property(v => v.Version).IsConcurrencyToken();

        // The days a vacation already made its entry for (at most 62 per vacation): a save fills only the others.
        var vacationDay = modelBuilder.Entity<ScheduledVacationDay>();
        vacationDay.ToTable(this.PortableTable("scheduled_vacation_day"));
        vacationDay.HasKey(d => new { d.VacationId, d.Day });
        vacationDay.Property(d => d.Day).HasPortableName(this, "made_on");
        vacationDay.HasOne<ScheduledVacation>().WithMany().HasForeignKey(d => d.VacationId).OnDelete(DeleteBehavior.Cascade);
        entry.HasIndex(e => e.ScheduledVacationId); // a vacation's entries (only vacation entries are not null)
        // Shared Entries (docs/specs/timesheet-productivity.md §3.10). No foreign key to the entries: a deleted source or colleague
        // entry leaves the offer, withdrawn, as the record of what was offered.
        var shared = modelBuilder.Entity<SharedEntry>();
        shared.ToTable(this.PortableTable("shared_entry"), t => t.HasAllowedValues<SharedEntryStatus>(this, "status"));
        shared.Property(x => x.Id).ValueGeneratedNever();
        shared.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        shared.HasOne<Professional>().WithMany().HasForeignKey(x => x.ColleagueProfessionalId).OnDelete(DeleteBehavior.Restrict);
        shared.HasIndex(x => new { x.ColleagueProfessionalId, x.Status, x.OfferedAt, x.Id }); // the colleague's inbox, keyset
        // An entry's offers; not unique: a colleague who rejected may be offered again, and LegalDesk 12 had duplicates (migrated as they are).
        shared.HasIndex(x => new { x.SourceEntryId, x.ColleagueProfessionalId });
        shared.HasIndex(x => x.ColleagueEntryId);
        shared.Property(x => x.OfferedBy).HasMaxLength(200);
        shared.Property(x => x.AnsweredBy).HasMaxLength(200);
        shared.Property(x => x.RejectionNote).HasMaxLength(SharedEntry.NoteMaxLength);
        shared.Property(x => x.LegacySource).HasMaxLength(60);
        shared.Property(x => x.LegacyId).HasMaxLength(100);
        shared.HasIndex(x => new { x.LegacySource, x.LegacyId }).IsUnique(); // ADR-0016; native rows have both null
        shared.Property(x => x.Version).IsConcurrencyToken();
        shared.Ignore(x => x.Syncs);

        // Missing Time Reminders and Leader digests sent (docs/specs/timesheet-productivity.md §3.3): one per User, kind and day.
        var notice = modelBuilder.Entity<MissingTimeNotice>();
        notice.ToTable(this.PortableTable("missing_time_notice"));
        notice.HasKey(n => new { n.Day, n.Kind, n.Login }); // today's sent notices are one range; the clean-up reads by day
        notice.Property(n => n.Login).HasMaxLength(200);
        notice.Property(n => n.Kind).HasMaxLength(20);

        // Narrative Shortcuts (docs/specs/timesheet-productivity.md §3.8): one active shortcut per abbreviation, held by the unique
        // index on active_key (the folded abbreviation while active, NULL while inactive: a partial index isn't portable). Inactive
        // ones may repeat an abbreviation, as LegalDesk 12 keeps one active and one inactive row per term.
        var shortcut = modelBuilder.Entity<NarrativeShortcut>();
        shortcut.ToTable(this.PortableTable("narrative_shortcut"));
        shortcut.Property(x => x.Id).ValueGeneratedNever();
        shortcut.Property(x => x.Abbreviation).HasMaxLength(NarrativeShortcut.AbbreviationMaxLength);
        shortcut.Property(x => x.AbbreviationKey).HasMaxLength(NarrativeShortcut.AbbreviationMaxLength);
        shortcut.Property(x => x.Expansion).HasMaxLength(NarrativeShortcut.ExpansionMaxLength);
        shortcut.HasIndex(x => new { x.AbbreviationKey, x.Id }); // the list's keyset
        shortcut.Property(x => x.ActiveKey).HasMaxLength(NarrativeShortcut.AbbreviationMaxLength);
        shortcut.HasIndex(x => x.ActiveKey).IsUnique(); // one active shortcut per abbreviation; inactive ones are null
        shortcut.Property(x => x.CreatedBy).HasMaxLength(200);
        shortcut.Property(x => x.UpdatedBy).HasMaxLength(200);
        shortcut.Property(x => x.LegacySource).HasMaxLength(60);
        shortcut.Property(x => x.LegacyId).HasMaxLength(100);
        shortcut.HasIndex(x => new { x.LegacySource, x.LegacyId }).IsUnique(); // ADR-0016; native rows have both null
        shortcut.Property(x => x.Version).IsConcurrencyToken();

        // Ways through a closed period (ADR-0042 §4).
        var unlock = modelBuilder.Entity<CutoffUnlock>();
        unlock.ToTable(this.PortableTable("cutoff_unlock"));
        unlock.Property(u => u.Id).ValueGeneratedNever();
        unlock.HasOne<Professional>().WithMany().HasForeignKey(u => u.ProfessionalId).OnDelete(DeleteBehavior.Restrict);
        unlock.HasIndex(u => new { u.ProfessionalId, u.Until });
        unlock.Property(u => u.From).HasPortableName(this, "from_day");
        unlock.Property(u => u.To).HasPortableName(this, "to_day");
        unlock.Property(u => u.Until).HasPortableName(this, "valid_until");
        unlock.Property(u => u.Reason).HasMaxLength(CutoffUnlock.ReasonMaxLength);
        unlock.Property(u => u.CreatedBy).HasMaxLength(200);
        unlock.Property(u => u.EndedBy).HasMaxLength(200);
        unlock.Property(u => u.LegacySource).HasMaxLength(60);
        unlock.Property(u => u.LegacyId).HasMaxLength(100);
        unlock.HasIndex(u => new { u.LegacySource, u.LegacyId }).IsUnique(); // ADR-0016; native rows have both null
        unlock.Property(u => u.Version).IsConcurrencyToken();

        var window = modelBuilder.Entity<ReclassificationWindow>();
        window.ToTable(this.PortableTable("reclassification_window"));
        window.Property(w => w.Id).ValueGeneratedNever();
        window.Ignore(w => w.Users);
        // The Users it names, one row each: "anyone" is no row (Oracle reads an empty text as NULL, ADR-0026).
        window.OwnsMany(w => w.UserLogins, user =>
        {
            user.ToTable(this.PortableTable("reclassification_window_user"));
            user.WithOwner().HasForeignKey("WindowId");
            user.Property<Guid>("WindowId").HasPortableName(this, "window_id");
            user.Property(u => u.Login).HasPortableName(this, "login").HasMaxLength(200);
            user.HasKey("WindowId", nameof(ReclassificationWindowUser.Login));
        });
        window.Navigation(w => w.UserLogins).HasField("_users");
        // client_id and matter_id are filters on Legal's records, checked when the window is created; no foreign key, so a
        // window never blocks Legal (a merged Client keeps its id, ADR-0028).
        window.HasOne<Professional>().WithMany().HasForeignKey(w => w.ProfessionalId).OnDelete(DeleteBehavior.Restrict);
        window.HasIndex(w => w.Until);
        window.Property(w => w.From).HasPortableName(this, "from_day");
        window.Property(w => w.To).HasPortableName(this, "to_day");
        window.Property(w => w.Until).HasPortableName(this, "valid_until");
        window.Property(w => w.Reason).HasMaxLength(ReclassificationWindow.ReasonMaxLength);
        window.Property(w => w.CreatedBy).HasMaxLength(200);
        window.Property(w => w.EndedBy).HasMaxLength(200);
        window.Property(w => w.LegacySource).HasMaxLength(60);
        window.Property(w => w.LegacyId).HasMaxLength(100);
        window.HasIndex(w => new { w.LegacySource, w.LegacyId }).IsUnique();
        window.Property(w => w.Version).IsConcurrencyToken();

        var use = modelBuilder.Entity<TimeEntryCutoffUse>();
        use.ToTable(this.PortableTable("time_entry_cutoff_use"), t => t.HasAllowedValues<CutoffBypass>(this, "bypass"));
        use.Property(u => u.Id).ValueGeneratedNever();
        use.HasIndex(u => new { u.TimeEntryId, u.UsedAt }); // no foreign key: the audit outlives a deleted entry
        use.Property(u => u.Action).HasMaxLength(20);
        use.Property(u => u.Bypass).HasConversion<string>().HasMaxLength(30);
        use.Property(u => u.Permission).HasMaxLength(100);
        use.Property(u => u.Reason).HasMaxLength(TimeEntryCutoffUse.ReasonMaxLength);
        use.Property(u => u.UsedBy).HasMaxLength(200);

        // Work Groups (ADR-0043; docs/specs/work-groups.md).
        var group = modelBuilder.Entity<WorkGroup>();
        group.ToTable(this.PortableTable("work_group"));
        group.Property(g => g.Id).ValueGeneratedNever();
        group.Property(g => g.Name).HasMaxLength(WorkGroup.NameMaxLength); // unique ignoring case in the app only: legacy duplicates are kept
        group.Property(g => g.NameSearch).HasMaxLength(WorkGroup.NameMaxLength); // unique among native groups: SQL in the migration
        group.Ignore(g => g.Purposes);
        group.Ignore(g => g.LeadersOverMembers);
        group.Ignore(g => g.LeadersOverLeaders);
        group.Property(g => g.CreatedBy).HasMaxLength(200);
        group.Property(g => g.UpdatedBy).HasMaxLength(200);
        group.Property(g => g.LegacySource).HasMaxLength(60);
        group.Property(g => g.LegacyId).HasMaxLength(100);
        group.HasIndex(g => new { g.LegacySource, g.LegacyId }).IsUnique(); // ADR-0016; native rows have both null
        group.Property(g => g.Version).IsConcurrencyToken();
        group.Ignore(g => g.Members);
        group.Ignore(g => g.PastMembers);
        group.OwnsMany(g => g.Memberships, member =>
        {
            member.ToTable(this.PortableTable("work_group_member"), t => t.HasAllowedValues<WorkGroupRole, WorkGroup, WorkGroupMember>(this, "role"));
            member.WithOwner().HasForeignKey("WorkGroupId");
            member.Property<Guid>("WorkGroupId").HasPortableName(this, "work_group_id");
            member.HasKey(m => m.Id);
            member.Property(m => m.Id).ValueGeneratedNever();
            member.HasOne<Professional>().WithMany().HasForeignKey(m => m.ProfessionalId).OnDelete(DeleteBehavior.Restrict);
            member.HasIndex(m => m.ProfessionalId); // a Professional's groups, and the directory's first query
            member.HasIndex("WorkGroupId");
            // One current membership per Professional, group and role (Leader and Member at once is two): a partial unique index
            // written as SQL in the migrations.
            member.Property(m => m.Role).HasConversion<string>().HasMaxLength(10);
        });
        group.Navigation(g => g.Memberships).HasField("_members");

        var groupChange = modelBuilder.Entity<WorkGroupChange>();
        groupChange.ToTable(this.PortableTable("work_group_history"));
        groupChange.Property(c => c.Id).ValueGeneratedNever();
        groupChange.HasOne<WorkGroup>().WithMany().HasForeignKey(c => c.WorkGroupId).OnDelete(DeleteBehavior.Restrict);
        groupChange.HasIndex(c => new { c.WorkGroupId, c.ChangedAt });
        groupChange.Property(c => c.Change).HasPortableName(this, "change_text").HasMaxLength(WorkGroupChange.ChangeMaxLength);
        groupChange.Property(c => c.ChangedBy).HasMaxLength(200);
        // E-billing Code Sets (ADR-0037 §1): integrity only (unique keys, a task's phase inside its set); validity is the app's.
        var codeSet = modelBuilder.Entity<EbillingCodeSet>();
        codeSet.ToTable(this.PortableTable("ebilling_code_set"));
        codeSet.Property(s => s.Id).ValueGeneratedNever();
        codeSet.Property(s => s.Key).HasPortableName(this, "set_key").HasMaxLength(EbillingCodeSet.KeyMaxLength);
        codeSet.HasIndex(s => s.Key).IsUnique(); // stored upper case, so unique ignoring case
        codeSet.Property(s => s.Name).HasMaxLength(EbillingCodeSet.NameMaxLength);
        codeSet.Property(s => s.Description).HasMaxLength(EbillingCodeSet.DescriptionMaxLength);
        codeSet.Property(s => s.Source).HasMaxLength(EbillingCodeSet.SourceMaxLength);
        codeSet.Property(s => s.SourceVersion).HasMaxLength(200);
        codeSet.Property(s => s.Notice).HasMaxLength(EbillingCodeSet.NoticeMaxLength);
        codeSet.Property(s => s.SeedKey).HasMaxLength(EbillingCodeSet.KeyMaxLength);
        codeSet.Property(s => s.CreatedBy).HasMaxLength(200);
        codeSet.Property(s => s.UpdatedBy).HasMaxLength(200);
        codeSet.Property(s => s.Version).IsConcurrencyToken();
        codeSet.HasMany(s => s.Codes).WithOne().HasForeignKey(c => c.CodeSetId).OnDelete(DeleteBehavior.Restrict);
        codeSet.Navigation(s => s.Codes).HasField("_codes");

        var code = modelBuilder.Entity<EbillingCode>();
        code.ToTable(this.PortableTable("ebilling_code"), t => t.HasAllowedValues<EbillingCodeType>(this, "code_type"));
        code.Property(c => c.Id).ValueGeneratedNever();
        code.Property(c => c.Type).HasPortableName(this, "code_type").HasConversion<string>().HasMaxLength(20);
        code.Property(c => c.Code).HasPortableName(this, "code_text").HasMaxLength(EbillingCode.CodeMaxLength);
        code.Property(c => c.Name).HasMaxLength(EbillingCode.NameMaxLength);
        code.HasIndex(c => new { c.CodeSetId, c.Type, c.Code }).IsUnique(); // the save's lookup and the pickers' list
        code.HasOne<EbillingCode>().WithMany().HasForeignKey(c => c.PhaseId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>The same model on Oracle; it exists so EF keeps the Oracle migrations apart (Infrastructure/Migrations/Oracle).</summary>
public sealed class OracleTimeExpenseDbContext(DbContextOptions options) : TimeExpenseDbContext(options);

/// <summary>Lets `dotnet ef` create the PostgreSQL context at design time.</summary>
public sealed class TimeExpenseDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<TimeExpenseDbContext>(TimeExpenseModule.Name);

/// <summary>Lets `dotnet ef` create the Oracle context at design time.</summary>
public sealed class OracleTimeExpenseDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<OracleTimeExpenseDbContext>(TimeExpenseModule.Name, DatabaseProvider.Oracle);
