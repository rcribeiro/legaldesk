using System.Text.Json.Nodes;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage;

namespace LegalDesk.Modules.Legal.Infrastructure;

/// <summary>
/// The Legal module's tables inside one Tenant schema (ADR-0002).
/// Never call HasDefaultSchema here: the Tenant schema comes from the session (search_path / CURRENT_SCHEMA, ADR-0026).
/// </summary>
public class LegalDbContext(DbContextOptions options) : DbContext(options)
{
    public DbSet<Person> Persons => Set<Person>();
    public DbSet<Client> Clients => Set<Client>();
    public DbSet<Matter> Matters => Set<Matter>();
    public DbSet<MatterReviewer> MatterReviewers => Set<MatterReviewer>();
    public DbSet<PersonMerge> PersonMerges => Set<PersonMerge>();
    public DbSet<ClientStatusChange> ClientStatusChanges => Set<ClientStatusChange>();
    public DbSet<MatterStatusChange> MatterStatusChanges => Set<MatterStatusChange>();
    public DbSet<Office> Offices => Set<Office>();
    public DbSet<PracticeArea> PracticeAreas => Set<PracticeArea>();
    public DbSet<PracticeSubarea> PracticeSubareas => Set<PracticeSubarea>();
    public DbSet<PracticeGroup> PracticeGroups => Set<PracticeGroup>();
    public DbSet<ClientGroup> ClientGroups => Set<ClientGroup>();

    public DbSet<MatterSearchTerm> MatterSearchTerms => Set<MatterSearchTerm>();
    public DbSet<ClientSearchTerm> ClientSearchTerms => Set<ClientSearchTerm>();

    /// <summary>Every save keeps the Matter picker's search terms in step, in the same transaction (docs/specs/matter-search.md).</summary>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        await SearchTermsMaintenance.SyncAsync(this, cancellationToken);
        PublishValuationChanges();
        PublishNameChanges();
        return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        SearchTermsMaintenance.SyncAsync(this, CancellationToken.None).GetAwaiter().GetResult();
        PublishValuationChanges();
        PublishNameChanges();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public DbSet<LegalDesk.Platform.Messaging.Contracts.OutboxMessage> Outbox => Set<LegalDesk.Platform.Messaging.Contracts.OutboxMessage>();

    /// <summary>
    /// A Matter whose Client or legal Parent Matter changes values differently (Client rules, inherited rules, the parent's tariff):
    /// Billing's worker revalues it and its children, published in the same transaction (ADR-0041 §3).
    /// </summary>
    private void PublishValuationChanges()
    {
        var moved = ChangeTracker.Entries<Matter>()
            .Where(e => e.State == EntityState.Modified && (e.Property(m => m.ClientId).IsModified || e.Property(m => m.ParentMatterId).IsModified))
            .Select(e => e.Entity.Id).ToList();
        foreach (var scope in LegalDesk.Platform.Messaging.Contracts.ValuationScope.Chunked(moved, ids => new(Matters: ids)))
        {
            Outbox.Add(LegalDesk.Platform.Messaging.Contracts.OutboxMessage.Create(LegalDesk.Platform.Messaging.Contracts.ValuationScope.Kind, scope.ToJson(), DateTimeOffset.UtcNow));
        }
    }

    /// <summary>
    /// A Person renamed: modules that cache Person names (the review grid's billed-as choices) move their stamp, through the outbox,
    /// in the same transaction as the rename. One message per save; pending ones coalesce.
    /// </summary>
    private void PublishNameChanges()
    {
        var renamed = ChangeTracker.Entries<Person>().Where(e => e.State == EntityState.Modified && e.Property(p => p.Name).IsModified
            && !string.Equals(e.Property(p => p.Name).OriginalValue, e.Property(p => p.Name).CurrentValue, StringComparison.Ordinal))
            .Select(e => e.Entity.Id).ToList();
        var now = DateTimeOffset.UtcNow;
        if (renamed.Count > 0)
        {
            Outbox.Add(LegalDesk.Platform.Messaging.Contracts.OutboxMessage.Create(
                LegalDesk.Modules.Legal.Contracts.PersonNamesChanged.Kind, LegalDesk.Modules.Legal.Contracts.PersonNamesChanged.Scope, now));
        }

        // The same renames by Person, and the Matters whose code, title, Client or Responsible Partner changed, or whose Client's code
        // did, for modules that mirror those names by record (Billing's Pre-bill sections, ux-v2 §11).
        AddScopes(LegalDesk.Modules.Legal.Contracts.PersonRenamed.Kind, LegalDesk.Modules.Legal.Contracts.PersonRenamed.Persons, renamed, now);
        var matters = ChangeTracker.Entries<Matter>().Where(e => e.State == EntityState.Modified
                && (Changed(e, nameof(Matter.Code)) || Changed(e, nameof(Matter.Title)) || Changed(e, nameof(Matter.ClientId)) || Changed(e, nameof(Matter.ResponsiblePartnerId))))
            .Select(e => e.Entity.Id);
        AddScopes(LegalDesk.Modules.Legal.Contracts.MatterChanged.Kind, LegalDesk.Modules.Legal.Contracts.MatterChanged.Matters, matters, now);
        // A Client's code, or its Person (a merge moves the Client to the kept Person, whose name it then shows).
        var clients = ChangeTracker.Entries<Client>().Where(e => e.State == EntityState.Modified && (Changed(e, nameof(Client.Code)) || Changed(e, nameof(Client.PersonId))))
            .Select(e => e.Entity.Id);
        AddScopes(LegalDesk.Modules.Legal.Contracts.MatterChanged.Kind, LegalDesk.Modules.Legal.Contracts.MatterChanged.Clients, clients, now);
    }

    private static bool Changed(EntityEntry entry, string property)
    {
        var p = entry.Property(property);
        return p.IsModified && !Equals(p.OriginalValue, p.CurrentValue);
    }

    private void AddScopes(string kind, string name, IEnumerable<Guid> ids, DateTimeOffset now)
    {
        foreach (var scope in LegalDesk.Platform.Messaging.Contracts.OutboxIds.Scopes(name, ids))
        {
            Outbox.Add(LegalDesk.Platform.Messaging.Contracts.OutboxMessage.Create(kind, scope, now));
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        LegalDesk.Platform.Messaging.Contracts.OutboxModel.MapOutbox(modelBuilder, this); // the Messaging module owns the table (ADR-0041 §3)

        var person = modelBuilder.Entity<Person>();
        person.ToTable(this.PortableTable("person"), t => t.HasAllowedValues<PersonKind>(this, "kind"));
        person.Property(p => p.Kind).HasConversion<string>().HasMaxLength(20);
        person.Property(p => p.Name).HasMaxLength(255);
        person.Property(p => p.TradeName).HasMaxLength(200);
        person.Property(p => p.NameSearch).HasMaxLength(255); // search keys (ListText.SearchKey), written by the application
        person.Property(p => p.TradeNameSearch).HasMaxLength(200);
        person.Property(p => p.TaxId).HasMaxLength(14);
        person.Property(p => p.StateRegistration).HasMaxLength(30);
        person.Property(p => p.MunicipalRegistration).HasMaxLength(30);
        person.Property(p => p.Email).HasMaxLength(200);
        person.Property(p => p.Phone).HasMaxLength(60);
        person.Property(p => p.PhoneDigits).HasMaxLength(60);
        person.HasIndex(p => p.PhoneDigits); // the Clients list's phone filter (main phone)
        person.Property(p => p.CreatedBy).HasMaxLength(200);
        person.Property(p => p.LegacySource).HasMaxLength(60);
        person.Property(p => p.LegacyId).HasMaxLength(100);
        person.HasIndex(p => new { p.LegacySource, p.LegacyId }).IsUnique(); // ADR-0016; native rows have both null
        person.Property(p => p.UpdatedBy).HasMaxLength(200);
        person.Property(p => p.Version).IsConcurrencyToken();
        person.HasOne<Person>().WithMany().HasForeignKey(p => p.MergedIntoId).OnDelete(DeleteBehavior.Restrict); // tombstone → kept
        person.HasIndex(p => p.NameSearch); // the Clients and Matters lists' default sort and name filter (docs/ux/list-parity.md)
        person.HasIndex(p => p.TaxId); // not unique: migrated duplicates are allowed until merged; the application refuses new ones (ADR-0028)
        person.OwnsMany(p => p.Addresses, address =>
        {
            // Only a Brazilian address points at a Municipality (integrity, ADR-0003). "Brazilian ⇒ Municipality" is not a
            // constraint: a migrated address that matched none keeps its text with a Data Issue; the application requires one
            // for new or changed Brazilian addresses (ADR-0032).
            address.ToTable(this.PortableTable("person_address"), t => t.HasCheckConstraint(
                "CK_PERSON_ADDRESS_MUNICIPALITY_CODE",
                this.IsOracle() ? "MUNICIPALITY_CODE IS NULL OR COUNTRY = 'BR'" : "municipality_code IS NULL OR country = 'BR'"));
            address.WithOwner().HasForeignKey("PersonId");
            address.HasKey(a => a.Id);
            address.Property(a => a.Id).ValueGeneratedNever();
            address.Property(a => a.Street).HasMaxLength(300);
            address.Property(a => a.Number).HasMaxLength(20).HasPortableName(this, "street_number");
            address.Property(a => a.Complement).HasMaxLength(100);
            address.Property(a => a.District).HasMaxLength(100);
            address.Property(a => a.PostalCode).HasMaxLength(20);
            address.Property(a => a.City).HasMaxLength(100);
            address.Property(a => a.State).HasMaxLength(60);
            address.Property(a => a.Country).HasMaxLength(2);
            // A foreign key to the Localities module's municipality table, written in the migration (ADR-0031).
            address.Property(a => a.MunicipalityCode).HasMaxLength(7);
            address.HasIndex(a => a.MunicipalityCode);
            address.Property(a => a.LegacyId).HasMaxLength(100);
            address.Property(a => a.Label).HasMaxLength(60);
            // Kept from when a Matter Payor's (person_id, address_id) referenced an address of that same Person (ADR-0045 moved Payors to Billing).
            address.HasIndex("PersonId", nameof(Address.Id)).IsUnique();
        });
        person.Navigation(p => p.Addresses).HasField("_addresses");
        person.Ignore(p => p.ActiveAddresses);

        // Contact Points (ADR-0035): one table per kind (ADR-0031 §5), archived instead of deleted, so other modules may reference them.
        person.OwnsMany(p => p.Emails, email =>
        {
            email.ToTable(this.PortableTable("person_email"));
            email.WithOwner().HasForeignKey("PersonId");
            email.HasKey(e => e.Id);
            email.Property(e => e.Id).ValueGeneratedNever();
            email.Property(e => e.Address).HasMaxLength(200);
            email.Property(e => e.Label).HasMaxLength(60);
            email.Property(e => e.LegacyId).HasMaxLength(100);
            email.HasIndex("PersonId", nameof(PersonEmail.Id)).IsUnique(); // a role's (person_id, email_id) reference (ADR-0035 §1)
        });
        person.Navigation(p => p.Emails).HasField("_emails");
        person.OwnsMany(p => p.Phones, phone =>
        {
            phone.ToTable(this.PortableTable("person_phone"), t => t.HasAllowedValues<PhoneKind, Person, PersonPhone>(this, "kind"));
            phone.WithOwner().HasForeignKey("PersonId");
            phone.HasKey(e => e.Id);
            phone.Property(e => e.Id).ValueGeneratedNever();
            phone.Property(e => e.Number).HasMaxLength(60).HasPortableName(this, "phone_number"); // 30 typed; migrated text up to 60
            phone.Property(e => e.Digits).HasMaxLength(60);
            phone.Property(e => e.Kind).HasConversion<string>().HasMaxLength(20);
            phone.Property(e => e.WhatsApp).HasPortableName(this, "whatsapp");
            phone.Property(e => e.Label).HasMaxLength(60);
            phone.Property(e => e.LegacyId).HasMaxLength(100);
            phone.HasIndex(e => e.Digits); // finding a Person by phone (docs/specs/person-contacts-and-names.md, Volumes and performance)
            phone.HasIndex("PersonId", nameof(PersonPhone.Id)).IsUnique();
        });
        person.Navigation(p => p.Phones).HasField("_phones");
        person.OwnsMany(p => p.SocialProfiles, profile =>
        {
            profile.ToTable(this.PortableTable("person_social_profile"), t => t.HasAllowedValues<SocialNetwork, Person, PersonSocialProfile>(this, "network"));
            profile.WithOwner().HasForeignKey("PersonId");
            profile.HasKey(e => e.Id);
            profile.Property(e => e.Id).ValueGeneratedNever();
            profile.Property(e => e.Network).HasConversion<string>().HasMaxLength(20);
            profile.Property(e => e.Handle).HasMaxLength(300);
            profile.Property(e => e.HandleKey).HasMaxLength(300);
            profile.Property(e => e.ExternalId).HasMaxLength(200);
            profile.Property(e => e.Label).HasMaxLength(60);
            profile.Property(e => e.LegacyId).HasMaxLength(100);
            profile.HasIndex("PersonId", nameof(PersonSocialProfile.Id)).IsUnique();
        });
        person.Navigation(p => p.SocialProfiles).HasField("_socialProfiles");

        var client = modelBuilder.Entity<Client>();
        client.ToTable(this.PortableTable("client"), t =>
        {
            t.HasAllowedValues<ClientStage>(this, "stage");
            t.HasAllowedValues<OpenStatus>(this, "status");
        });
        client.Property(c => c.Code).HasMaxLength(50);
        client.HasIndex(c => c.Code).IsUnique();
        client.HasIndex(c => c.OpenedOn); // a list sort key and date filter (docs/ux/list-parity.md)
        client.HasOne(c => c.Person).WithMany().HasForeignKey(c => c.PersonId).OnDelete(DeleteBehavior.Restrict);
        client.Property(c => c.Stage).HasConversion<string>().HasMaxLength(20);
        client.Property(c => c.Status).HasConversion<string>().HasMaxLength(20);
        client.Property(c => c.Notes).HasMaxLength(10_000);
        // Professional references (ADR-0051): their foreign keys are added by Time & Expense's migration ProfessionalReferences.
        client.Property(c => c.ResponsiblePartnerId).HasPortableName(this, "responsible_professional_id").ReferencesProfessional();
        client.HasIndex(c => c.ResponsiblePartnerId); // a list filter (docs/specs/pilot-fields.md §4)
        client.HasOne(c => c.ClientGroup).WithMany().HasForeignKey(c => c.ClientGroupId).OnDelete(DeleteBehavior.Restrict);
        client.Property(c => c.CreatedBy).HasMaxLength(200);
        client.Property(c => c.LegacySource).HasMaxLength(60);
        client.Property(c => c.LegacyId).HasMaxLength(100);
        client.HasIndex(c => new { c.LegacySource, c.LegacyId }).IsUnique(); // ADR-0016; native rows have both null
        client.Property(c => c.UpdatedBy).HasMaxLength(200);
        client.Property(c => c.Version).IsConcurrencyToken();
        client.JsonColumn(c => c.CustomFields, this, "custom_fields").HasConversion(
            v => v.ToJsonString(null),
            s => (JsonNode.Parse(s, null, default) as JsonObject) ?? new JsonObject(),
            new ValueComparer<JsonObject>((a, b) => a!.ToJsonString(null) == b!.ToJsonString(null), v => v.ToJsonString(null).GetHashCode(StringComparison.Ordinal), v => v.DeepClone().AsObject()));

        var matter = modelBuilder.Entity<Matter>();
        matter.ToTable(this.PortableTable("matter"), t => t.HasAllowedValues<OpenStatus>(this, "status"));
        matter.HasOne(m => m.Client).WithMany().HasForeignKey(m => m.ClientId).OnDelete(DeleteBehavior.Restrict);
        matter.HasOne(m => m.ParentMatter).WithMany().HasForeignKey(m => m.ParentMatterId).OnDelete(DeleteBehavior.Restrict);
        matter.Property(m => m.Number).HasMaxLength(50).HasPortableName(this, "matter_number");
        matter.Property(m => m.Title).HasMaxLength(200);
        matter.Property(m => m.NormalizedTitle).HasMaxLength(200);
        matter.Property(m => m.TitleSearch).HasMaxLength(200); // search key (ListText.SearchKey), written by the application
        matter.HasIndex(m => m.TitleSearch); // a list sort key (docs/ux/list-parity.md)
        matter.Property(m => m.Description).HasMaxLength(10_000);
        // Professional references (ADR-0051): their foreign keys are added by Time & Expense's migration ProfessionalReferences.
        matter.Property(m => m.ResponsiblePartnerId).HasPortableName(this, "responsible_professional_id").ReferencesProfessional();
        matter.Property(m => m.RequestingProfessionalId).ReferencesProfessional();
        matter.Property(m => m.OriginatingProfessionalId).ReferencesProfessional();
        matter.Property(m => m.ReviewerProfessionalId).ReferencesProfessional();
        matter.HasIndex(m => m.ResponsiblePartnerId); // list filters (docs/specs/pilot-fields.md §4)
        matter.HasIndex(m => m.RequestingProfessionalId);
        matter.HasIndex(m => m.OriginatingProfessionalId);
        matter.HasIndex(m => m.ReviewerProfessionalId);
        matter.HasOne(m => m.Office).WithMany().HasForeignKey(m => m.OfficeId).OnDelete(DeleteBehavior.Restrict);
        matter.HasOne(m => m.PracticeArea).WithMany().HasForeignKey(m => m.PracticeAreaId).OnDelete(DeleteBehavior.Restrict);
        matter.HasOne(m => m.PracticeSubarea).WithMany().HasForeignKey(m => m.PracticeSubareaId).OnDelete(DeleteBehavior.Restrict);
        matter.Property(m => m.Status).HasConversion<string>().HasMaxLength(20);
        matter.Property(m => m.CreatedBy).HasMaxLength(200);
        matter.Property(m => m.LegacySource).HasMaxLength(60);
        matter.Property(m => m.LegacyId).HasMaxLength(100);
        matter.HasIndex(m => new { m.LegacySource, m.LegacyId }).IsUnique(); // ADR-0016; native rows have both null
        matter.Property(m => m.UpdatedBy).HasMaxLength(200);
        matter.Property(m => m.Version).IsConcurrencyToken();
        matter.HasIndex(m => new { m.ClientId, m.Number }).IsUnique();
        matter.HasIndex(m => m.Number); // numbering for the whole firm checks a typed number across Clients (ADR-0049)
        matter.Property(m => m.Code).HasMaxLength(MatterCodeFormat.MaxCodeLength); // written by the application (ADR-0049)
        matter.Property(m => m.CodeKey).HasMaxLength(MatterCodeFormat.MaxCodeLength);
        matter.HasIndex(m => m.CodeKey).IsUnique(); // a Matter Code is unique in the Tenant, whatever the separators (ADR-0052)
        matter.Property(m => m.CodeFormat).HasMaxLength(MatterCodeFormat.MaxPatternLength);
        matter.HasIndex(m => m.CodeFormat); // finds the Matters a format change hasn't rewritten yet
        matter.HasIndex(m => new { m.ClientId, m.NormalizedTitle }).IsUnique();
        matter.HasIndex(m => m.OpenedOn); // a list sort key and date filter (docs/ux/list-parity.md)
        matter.JsonColumn(m => m.CustomFields, this, "custom_fields").HasConversion(
            v => v.ToJsonString(null),
            s => (JsonNode.Parse(s, null, default) as JsonObject) ?? new JsonObject(),
            new ValueComparer<JsonObject>((a, b) => a!.ToJsonString(null) == b!.ToJsonString(null), v => v.ToJsonString(null).GetHashCode(StringComparison.Ordinal), v => v.DeepClone().AsObject()));
        // Other Reviewers (ADR-0053 §3): the foreign key to professional is added by Time & Expense's migration MatterReviewerProfessional.
        matter.HasMany(m => m.OtherReviewers).WithOne().HasForeignKey(r => r.MatterId).OnDelete(DeleteBehavior.Cascade);
        matter.Navigation(m => m.OtherReviewers).UsePropertyAccessMode(PropertyAccessMode.Field);
        var reviewer = modelBuilder.Entity<MatterReviewer>();
        // position: the stored order of a Matter's Other Reviewers (prebill-review.md §3.2), read with the Matter (≤ 20 rows), so no index.
        reviewer.ToTable(this.PortableTable("matter_reviewer"), t => t.HasRange(this, "position", 0m, 9_999m));
        reviewer.HasKey(r => new { r.MatterId, r.ProfessionalId });
        reviewer.Property(r => r.ProfessionalId).ReferencesProfessional();
        reviewer.HasIndex(r => r.ProfessionalId); // the Matters list's reviewerAny filter and the Matter review route (Spec §4)
        reviewer.Property(r => r.AddedBy).HasMaxLength(200);
        reviewer.Property(r => r.LegacySource).HasMaxLength(60);
        reviewer.Property(r => r.LegacyId).HasMaxLength(100);
        // Payors moved to the Billing Arrangement (ADR-0045 §4): Billing's MovePayorsToArrangements migration copied matter_payor and dropped it.

        var merge = modelBuilder.Entity<PersonMerge>();
        merge.ToTable(this.PortableTable("person_merge"));
        merge.Property(m => m.Id).ValueGeneratedNever();
        merge.Property(m => m.MergedBy).HasMaxLength(200);
        merge.JsonColumn(m => m.MergedIdentity, this, "merged_identity");
        merge.HasOne<Person>().WithMany().HasForeignKey(m => m.KeptPersonId).OnDelete(DeleteBehavior.Restrict);
        merge.HasOne<Person>().WithMany().HasForeignKey(m => m.MergedPersonId).OnDelete(DeleteBehavior.Restrict);
        merge.HasIndex(m => m.MergedPersonId).IsUnique(); // a Person is merged at most once

        // One history table per kind of record, each with its foreign key (no polymorphic entity_type + entity_id).
        modelBuilder.Ignore<StatusChange>();
        var clientChange = modelBuilder.Entity<ClientStatusChange>();
        clientChange.ToTable(this.PortableTable("client_status_change"), t => t.HasAllowedValues<StatusChangeKind>(this, "kind"));
        clientChange.Property(c => c.EntityId).HasPortableName(this, "client_id");
        clientChange.HasOne<Client>().WithMany().HasForeignKey(c => c.EntityId).OnDelete(DeleteBehavior.Restrict);
        clientChange.HasIndex(c => new { c.EntityId, c.ChangedAt });
        var matterChange = modelBuilder.Entity<MatterStatusChange>();
        matterChange.ToTable(this.PortableTable("matter_status_change"), t => t.HasAllowedValues<StatusChangeKind>(this, "kind"));
        matterChange.Property(c => c.EntityId).HasPortableName(this, "matter_id");
        matterChange.HasOne<Matter>().WithMany().HasForeignKey(c => c.EntityId).OnDelete(DeleteBehavior.Restrict);
        matterChange.HasIndex(c => new { c.EntityId, c.ChangedAt });
        foreach (var history in new[] { clientChange.Metadata, matterChange.Metadata })
        {
            modelBuilder.Entity(history.ClrType, h =>
            {
                h.HasKey(nameof(StatusChange.Id));
                h.Property<StatusChangeKind>(nameof(StatusChange.Kind)).HasConversion<string>().HasMaxLength(40);
                h.Property<string?>(nameof(StatusChange.Reason)).HasMaxLength(2000).IsRequired(false); // optional when unblocking or reactivating
                h.Property<string>(nameof(StatusChange.ChangedBy)).HasMaxLength(200);
            });
        }

        // Reference Lists (docs/specs/pilot-fields.md §1): one table each, never deleted, so records reference them with foreign keys.
        var office = ReferenceList<Office>(modelBuilder, "office");
        // Only a Brazilian Office has a Municipality (integrity, ADR-0003); its foreign key to the Localities module's
        // municipality table is written in the migration (ADR-0031, ADR-0054 §2).
        office.ToTable(this.PortableTable("office"), t => t.HasCheckConstraint(
            "CK_OFFICE_MUNICIPALITY_CODE",
            this.IsOracle() ? "MUNICIPALITY_CODE IS NULL OR COUNTRY_CODE = 'BR'" : "municipality_code IS NULL OR country_code = 'BR'"));
        office.Property(o => o.CountryCode).HasMaxLength(2).HasDefaultValue(Office.DefaultCountry);
        office.Property(o => o.MunicipalityCode).HasMaxLength(7);
        office.HasIndex(o => o.MunicipalityCode);
        ReferenceList<PracticeArea>(modelBuilder, "practice_area");
        ReferenceList<PracticeGroup>(modelBuilder, "practice_group");
        ReferenceList<ClientGroup>(modelBuilder, "client_group");
        var subarea = ReferenceList<PracticeSubarea>(modelBuilder, "practice_subarea");
        subarea.HasOne<PracticeArea>().WithMany().HasForeignKey(s => s.PracticeAreaId).OnDelete(DeleteBehavior.Restrict);
        subarea.HasIndex(s => new { s.PracticeAreaId, s.NameSearch });

        // The Matter picker's search terms (docs/specs/matter-search.md). Terms compare byte by byte on both databases
        // (PostgreSQL "C", Oracle BINARY), so a prefix is an index range scan (docs/ux/list-parity.md).
        var matterTerm = modelBuilder.Entity<MatterSearchTerm>();
        matterTerm.ToTable(this.PortableTable("matter_search_term"), t => t.HasCheckConstraint(
            "CK_MATTER_SEARCH_TERM_SOURCE", this.IsOracle() ? "SOURCE IN ('title', 'code')" : "source IN ('title', 'code')"));
        matterTerm.HasKey(t => new { t.MatterId, t.Term }); // also rewrites a Matter's rows by matter_id
        matterTerm.Property(t => t.Term).HasMaxLength(SearchTerms.MaxLength);
        matterTerm.Property(t => t.Source).HasMaxLength(10);
        matterTerm.HasOne<Matter>().WithMany().HasForeignKey(t => t.MatterId).OnDelete(DeleteBehavior.Cascade);
        matterTerm.HasOne<Client>().WithMany().HasForeignKey(t => t.ClientId).OnDelete(DeleteBehavior.Restrict);
        matterTerm.HasIndex(t => new { t.Term, t.ClientId, t.MatterId }); // a word's Matters across the Tenant, index only
        matterTerm.HasIndex(t => new { t.ClientId, t.Term, t.MatterId }); // a word's Matters of one Client (the chip), index only
        var clientTerm = modelBuilder.Entity<ClientSearchTerm>();
        clientTerm.ToTable(this.PortableTable("client_search_term"));
        clientTerm.HasKey(t => new { t.ClientId, t.Term });
        clientTerm.Property(t => t.Term).HasMaxLength(SearchTerms.MaxLength);
        clientTerm.HasOne<Client>().WithMany().HasForeignKey(t => t.ClientId).OnDelete(DeleteBehavior.Cascade);
        clientTerm.HasIndex(t => new { t.Term, t.ClientId });
        matter.Property(m => m.NumberSort).HasMaxLength(50);
        matter.HasIndex(m => new { m.ClientId, m.NumberSort }); // a Client's Matters, highest number first (the picker's Client chip)
        matter.HasIndex(m => new { m.ClientId, m.Id }); // a Client's first Matters by id: the Matters list's seed for a broad search
        if (!this.IsOracle())
        {
            matterTerm.Property(t => t.Term).UseCollation("C");
            clientTerm.Property(t => t.Term).UseCollation("C");
            // CNPJ/CPF prefixes are range scans too: byte order, as Oracle's BINARY (a CNPJ root ending in 9 must not depend on
            // the locale's ordering of ':' after '9').
            person.Property(p => p.TaxId).UseCollation("C");
            matter.Property(m => m.NumberSort).UseCollation("C"); // byte order, as Oracle
            matter.Property(m => m.CodeKey).UseCollation("C"); // prefix range scans (a Client's codes), byte order as Oracle
        }

        modelBuilder.Entity<Counter>(counter =>
        {
            counter.ToTable(this.PortableTable("counter"));
            counter.HasKey(c => c.Key);
            counter.Property(c => c.Key).HasMaxLength(100).HasPortableName(this, "counter_key");
            counter.Property(c => c.Value).HasPortableName(this, "counter_value");
        });
    }

    private Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<T> ReferenceList<T>(ModelBuilder modelBuilder, string table)
        where T : ReferenceListEntry
    {
        var entry = modelBuilder.Entity<T>();
        entry.ToTable(this.PortableTable(table));
        entry.HasKey(e => e.Id);
        entry.Property(e => e.Id).ValueGeneratedNever();
        entry.Property(e => e.Code).HasMaxLength(ReferenceListEntry.CodeMaxLength);
        entry.Property(e => e.Name).HasMaxLength(ReferenceListEntry.NameMaxLength);
        entry.Property(e => e.NameSearch).HasMaxLength(ReferenceListEntry.NameMaxLength); // search key, written by the application
        entry.Property(e => e.NameEn).HasMaxLength(ReferenceListEntry.NameMaxLength);
        entry.Property(e => e.NameEs).HasMaxLength(ReferenceListEntry.NameMaxLength);
        entry.Property(e => e.CreatedBy).HasMaxLength(200);
        entry.Property(e => e.UpdatedBy).HasMaxLength(200);
        entry.Property(e => e.LegacySource).HasMaxLength(60);
        entry.Property(e => e.LegacyId).HasMaxLength(100);
        entry.Property(e => e.Version).IsConcurrencyToken();
        entry.HasIndex(e => new { e.LegacySource, e.LegacyId }).IsUnique(); // ADR-0016; native rows have both null
        entry.HasIndex(e => e.NameSearch); // the screens' and pickers' order; the lists' sort by this entry's name
        entry.HasIndex(e => e.Code); // not unique: migrated duplicates stay until renamed; the application refuses new ones
        return entry;
    }

    /// <summary>Raises a counter to at least <paramref name="value"/> (never lowers it): new numbers continue after migrated ones.</summary>
    public async Task SetCounterAtLeastAsync(string key, long value, CancellationToken cancellationToken)
    {
        if (this.IsOracle())
        {
            // Two first MERGEs of a new key at once both insert; the loser sees the row on its second try (statement-level
            // rollback in Oracle, the transaction goes on).
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    await Database.ExecuteSqlAsync($"""
                        MERGE INTO COUNTER c USING (SELECT {key} AS K, {value} AS V FROM DUAL) s ON (c.COUNTER_KEY = s.K)
                        WHEN MATCHED THEN UPDATE SET c.COUNTER_VALUE = GREATEST(c.COUNTER_VALUE, s.V)
                        WHEN NOT MATCHED THEN INSERT (COUNTER_KEY, COUNTER_VALUE) VALUES (s.K, s.V)
                        """, cancellationToken);
                    break;
                }
                catch (Oracle.ManagedDataAccess.Client.OracleException e) when (e.Number == 1 && attempt == 0)
                {
                }
            }

            return;
        }
        await Database.ExecuteSqlAsync(
            $"INSERT INTO counter (counter_key, counter_value) VALUES ({key}, {value}) ON CONFLICT (counter_key) DO UPDATE SET counter_value = GREATEST(counter.counter_value, EXCLUDED.counter_value)",
            cancellationToken);
    }

    /// <summary>Sets a counter to exactly <paramref name="value"/> (a marker, not a sequence), locking its row until the transaction ends.</summary>
    public async Task SetCounterAsync(string key, long value, CancellationToken cancellationToken)
    {
        if (this.IsOracle())
        {
            // Two first MERGEs of a new key at once both insert; the loser sees the row on its second try (statement-level
            // rollback in Oracle, the transaction goes on).
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    await Database.ExecuteSqlAsync($"""
                        MERGE INTO COUNTER c USING (SELECT {key} AS K, {value} AS V FROM DUAL) s ON (c.COUNTER_KEY = s.K)
                        WHEN MATCHED THEN UPDATE SET c.COUNTER_VALUE = s.V
                        WHEN NOT MATCHED THEN INSERT (COUNTER_KEY, COUNTER_VALUE) VALUES (s.K, s.V)
                        """, cancellationToken);
                    break;
                }
                catch (Oracle.ManagedDataAccess.Client.OracleException e) when (e.Number == 1 && attempt == 0)
                {
                }
            }

            return;
        }
        await Database.ExecuteSqlAsync(
            $"INSERT INTO counter (counter_key, counter_value) VALUES ({key}, {value}) ON CONFLICT (counter_key) DO UPDATE SET counter_value = EXCLUDED.counter_value",
            cancellationToken);
    }

    /// <summary>A counter's value, or null when it was never set.</summary>
    public async Task<long?> CounterAsync(string key, CancellationToken cancellationToken) =>
        await Set<Counter>().AsNoTracking().Where(c => c.Key == key).Select(c => (long?)c.Value).FirstOrDefaultAsync(cancellationToken);

    /// <summary>Atomically returns the next number for a key (Client codes, Matter numbers per Client).</summary>
    public async Task<long> NextAsync(string key, CancellationToken cancellationToken)
    {
        if (!this.IsOracle())
        {
            return (await Database.SqlQuery<long>(
                $"INSERT INTO counter (counter_key, counter_value) VALUES ({key}, 1) ON CONFLICT (counter_key) DO UPDATE SET counter_value = counter.counter_value + 1 RETURNING counter_value AS \"Value\"")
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
              UPDATE COUNTER SET COUNTER_VALUE = COUNTER_VALUE + 1 WHERE COUNTER_KEY = :k RETURNING COUNTER_VALUE INTO :v;
              IF SQL%ROWCOUNT = 0 THEN
                BEGIN
                  INSERT INTO COUNTER (COUNTER_KEY, COUNTER_VALUE) VALUES (:k, 1);
                  :v := 1;
                EXCEPTION WHEN DUP_VAL_ON_INDEX THEN
                  UPDATE COUNTER SET COUNTER_VALUE = COUNTER_VALUE + 1 WHERE COUNTER_KEY = :k RETURNING COUNTER_VALUE INTO :v;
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

/// <summary>The explicit registry of Legal's columns that reference Time &amp; Expense's Professional (ADR-0051).</summary>
public static class ProfessionalReferences
{
    /// <summary>The model annotation that marks a column referencing <c>professional</c>; <c>ModuleOrderTests</c> reads it.</summary>
    public const string Annotation = "LegalDesk:References";

    /// <summary>
    /// Marks a column whose foreign key to <c>professional</c> is added by a Time &amp; Expense migration (migrated after Legal).
    /// <c>ModuleOrderTests</c> fails while any marked column lacks it, on either provider.
    /// </summary>
    public static Microsoft.EntityFrameworkCore.Metadata.Builders.PropertyBuilder<T> ReferencesProfessional<T>(
        this Microsoft.EntityFrameworkCore.Metadata.Builders.PropertyBuilder<T> property) => property.HasAnnotation(Annotation, "professional");
}

/// <summary>A per-Tenant sequence used for business numbers.</summary>
public sealed class Counter
{
    public string Key { get; set; } = "";
    public long Value { get; set; }
}

/// <summary>The same model on Oracle; it exists so EF keeps the Oracle migrations apart (Infrastructure/Migrations/Oracle).</summary>
public sealed class OracleLegalDbContext(DbContextOptions options) : LegalDbContext(options);

/// <summary>Lets `dotnet ef` create the PostgreSQL context at design time.</summary>
public sealed class LegalDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<LegalDbContext>(LegalModule.Name);

/// <summary>Lets `dotnet ef` create the Oracle context at design time.</summary>
public sealed class OracleLegalDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<OracleLegalDbContext>(LegalModule.Name, DatabaseProvider.Oracle);
