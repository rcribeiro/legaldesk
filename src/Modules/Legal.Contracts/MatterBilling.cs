namespace LegalDesk.Modules.Legal.Contracts;

/// <summary>
/// How a Matter gets billed, decided by the module that owns Billing Arrangements (ADR-0045 §2, §4). Legal calls it, the
/// way it calls <see cref="IPersonsMergedHandler"/>: Payors and their billing addresses no longer live on the Matter.
/// </summary>
public interface IMatterBillingSetup
{
    /// <summary>
    /// A Matter was created in the app (and saved): it gets its own Billing Arrangement covering every kind of item from its
    /// opening month, with the Client's Person paying 100% at <see cref="NewMatter.ClientMainAddressId"/>. A child Matter (with a
    /// <see cref="NewMatter.ParentMatterId"/>) gets none: each kind joins the arrangement billing its parent's same kind that month.
    /// </summary>
    Task OnMatterCreatedAsync(NewMatter matter, string user, CancellationToken cancellationToken);

    /// <summary>
    /// Before a Matter is made a child of <paramref name="parentMatterId"/>: null when its coverage from the current month on (every
    /// future-dated row) already rides the parent's arrangements, else a sentence saying which (the Matter save is refused with it; the
    /// User moves the coverage first).
    /// </summary>
    Task<string?> ChildCoverageProblemAsync(Guid matterId, Guid parentMatterId, CancellationToken cancellationToken);

    /// <summary>
    /// After a Matter was saved as a child of <paramref name="parentMatterId"/>: Billing makes its coverage from the current month on follow
    /// the parent's, under the Matter's lock (closes the race between the check and the save).
    /// </summary>
    Task OnParentSetAsync(Guid matterId, Guid parentMatterId, string user, CancellationToken cancellationToken);

    /// <summary>
    /// Pre-load: migrated Matters (already saved) and the Payor the legacy gave each. Re-runnable: each Matter's own arrangement
    /// is matched by the Matter's legacy key, and its Payors are replaced by the legacy one.
    /// </summary>
    Task SyncMigratedMattersAsync(IReadOnlyList<MigratedMatter> matters, CancellationToken cancellationToken);
}

/// <summary>
/// A Matter just created, with what its own Billing Arrangement copies from it and its Client. <paramref name="OfficeId"/>, the Matter's
/// Office, is its billing office until the Client has a billing office of its own (docs/specs/billing-arrangements.md §1.3).
/// </summary>
public sealed record NewMatter(
    Guid MatterId, string Number, string Title, DateOnly OpenedOn, Guid ClientId, Guid ClientPersonId, Guid? ClientMainAddressId, Guid? ParentMatterId = null,
    Guid? OfficeId = null);

/// <summary>A migrated Matter, its legacy key and the Payor resolved from the legacy (at 100%).</summary>
public sealed record MigratedMatter(
    Guid MatterId, string Number, string Title, DateOnly OpenedOn, Guid ClientId, string LegacySource, string LegacyId, Guid PayorPersonId, Guid? PayorAddressId);

/// <summary>
/// What other modules know about a Person's roles that Legal's own screens show (ADR-0031 §4): the module that holds
/// Payors answers for them.
/// </summary>
public interface IPersonRoleReferences
{
    /// <summary>For each of these Persons, how many Billing Arrangements it pays (Persons that pay none are left out).</summary>
    Task<IReadOnlyDictionary<Guid, int>> PayorCountsAsync(IReadOnlyCollection<Guid> personIds, CancellationToken cancellationToken);

    /// <summary>
    /// When one of these addresses of the Person is a Payor's billing address, a sentence naming where (to refuse removing it
    /// with a clear reason); null when none is used.
    /// </summary>
    Task<string?> DescribeAddressUseAsync(Guid personId, IReadOnlyCollection<Guid> addressIds, CancellationToken cancellationToken);
}

/// <summary>
/// The Data Issues the Pre-load raises on a migrated Matter about its legacy Payor (docs/specs/migration-clients-matters.md).
/// Payors live on the Billing Arrangement now (ADR-0045 §4), so saving the Matter's own arrangement with valid Payors resolves them.
/// </summary>
public static class MatterPayorIssues
{
    /// <summary>The Data Issues entity of Matters.</summary>
    public const string Entity = "matter";

    public const string FallbackToClient = "payor-fallback-to-client";
    public const string ContactAddressOfOtherPerson = "payor-contact-address-of-other-person";
    public const string AddressNotFound = "payor-address-not-found";

    /// <summary>The legacy had the same Person twice as a Payor of the Matter; both rows were migrated (raised by Billing's migration).</summary>
    public const string Duplicate = "payor-duplicate";

    /// <summary>
    /// Every code a valid save of the arrangement that bills the Matter's fees settles, and a save of the Matter never does: the legacy
    /// Payor's, and those Billing's Pre-load raises (<see cref="RaisedByBillingPreload"/>).
    /// </summary>
    public static IReadOnlyList<string> Codes { get; } =
        [FallbackToClient, ContactAddressOfOtherPerson, AddressNotFound, Duplicate, CoverageConflict, ArrangementCreated, PayorSharesNot100, PayorNotMigrated,
            PayorSuggestedDiscountNotApplied, PayorSuggestedTermsNotApplied, MemberDiffers, PayorRepeated, InvoiceCopyNotMigrated, MatterDiscountInvalid,
            GroupMemberOwnPayors, GroupMotherNotMigrated, LegacyRuleNotApplied, CoverageLeftOnRule, MethodTermsInvalid,
            CorrectionTermsIncomplete, CorrectionPeriodicityUnderAYear, FixedTermsInvalid, PayorBillingOfficeDiffers];

    /// <summary>
    /// The Matter was in two LegalDesk 12 billing rules: it went to the most recently created one (raised by Billing's Pre-load,
    /// docs/specs/billing-arrangements.md §8). The value names both rules.
    /// </summary>
    public const string CoverageConflict = "coverage-conflict";

    /// <summary>The Matter was in no LegalDesk 12 billing rule: it keeps its own Billing Arrangement (raised by Billing's Pre-load).</summary>
    public const string ArrangementCreated = "arrangement-created";

    /// <summary>The Matter's billing rule had Payor shares that don't add up to 100% (raised by Billing's Pre-load). The value is their sum.</summary>
    public const string PayorSharesNot100 = "payor-shares-not-100";

    /// <summary>A Payor of the Matter's billing rule wasn't migrated and was left out (raised by Billing's Pre-load). The value is its legacy id.</summary>
    public const string PayorNotMigrated = "payor-not-migrated";

    /// <summary>
    /// A Payor of the Matter's billing rule had a suggested discount (LegalDesk 12 <c>CAD_REGRA_FATURAMENTO_PAGADOR.DESCONTO_PADRAO</c>,
    /// not zero) that no LegalDesk 12 computation ever applied to an invoice, so it is not migrated as the Payor's discount (raised by
    /// Billing's Pre-load; docs/specs/billing-arrangements.md §8). Informational: the firm sets it on the arrangement to apply it.
    /// The value names the Payor and the percentage.
    /// </summary>
    public const string PayorSuggestedDiscountNotApplied = "payor-suggested-discount-not-applied";

    /// <summary>
    /// Like <see cref="PayorSuggestedDiscountNotApplied"/> for the Payor's currency and invoice and cover-letter languages
    /// (<c>ID_MOEDA</c>, <c>ID_IDIOMARELATORIO</c>, <c>ID_IDIOMACARTA</c>) when they differ from the arrangement's: never applied by
    /// LegalDesk 12, so not migrated. The value names the Payor and the legacy codes.
    /// </summary>
    public const string PayorSuggestedTermsNotApplied = "payor-suggested-terms-not-applied";

    /// <summary>
    /// A Caso of a SISJURI group whose currency, languages or Payors differ from the mother Caso's, whose settings the group's arrangement
    /// took (raised by Billing's Pre-load, docs/specs/billing-arrangements.md §8). The value lists the Caso's own legacy values.
    /// </summary>
    public const string MemberDiffers = "arrangement-member-differs";

    /// <summary>
    /// The SISJURI Caso's Payors name the same Person twice (two addresses of the Client filed under one Person): never merged, so the
    /// arrangement's Payors are left as they were (the Matter's own keeps Legal's Payor, a new group its mother's) for the firm to set
    /// (raised by Billing's Pre-load). The value lists the legacy addresses.
    /// </summary>
    public const string PayorRepeated = "payor-repeated";

    /// <summary>An invoice copy address of the SISJURI Caso (<c>RCR.COPIAFATURA</c>) wasn't brought over (raised by Billing's Pre-load).</summary>
    public const string InvoiceCopyNotMigrated = "invoice-copy-not-migrated";

    /// <summary>The SISJURI Caso's discount (<c>DESCPADRAO</c>) is outside −99.99 to 100: the Matter has no Matter discount (raised by Billing's Pre-load).</summary>
    public const string MatterDiscountInvalid = "matter-discount-invalid";

    /// <summary>
    /// The SISJURI Caso is a child of a mother/child group, so it rides the mother's arrangement, but SISJURI billed it with its own Payors,
    /// which differ from the mother's (<c>00 - Atualizacao.sql:22264-22270</c>); informational (raised by Billing's Pre-load). The value lists
    /// the child's legacy Payors as address codes and shares.
    /// </summary>
    public const string GroupMemberOwnPayors = "group-member-own-payors";

    /// <summary>
    /// The mother Caso of the SISJURI group wasn't brought over here (no Matter, two Matters, or billed by a LegalDesk 12 rule): the group's
    /// arrangement still took its settings (raised by Billing's Pre-load). The value names the mother and why.
    /// </summary>
    public const string GroupMotherNotMigrated = "group-mother-not-migrated";

    /// <summary>
    /// The SISJURI Caso's <c>LIMHORADESC</c> is out of range for its method (hours below zero; a Valor mínimo percentage outside 0-100): the
    /// arrangement's Misto allowance or Valor mínimo calculation stays blank until someone sets it (raised by Billing's Pre-load,
    /// billing-methods-m3.md §6). The value is the legacy column and value.
    /// </summary>
    public const string MethodTermsInvalid = "method-terms-invalid";

    /// <summary>
    /// The Matter was in an active LegalDesk 12 BackOffice billing rule, but LegalDesk 12 wasn't the back-office (<c>LD_BACKOFFICE</c> not
    /// L), so the rule never billed and wasn't brought over; SISJURI's billing of the Matter was (raised by Billing's Pre-load). The value names the rules.
    /// </summary>
    public const string LegacyRuleNotApplied = "legacy-rule-not-applied";

    /// <summary>
    /// A LegalDesk 12 rule stopped billing the Matter (the rule became inactive, the Matter left it, or LegalDesk 12 wasn't the
    /// back-office) but the Matter has no own arrangement to go back to: its coverage stays on the rule's arrangement, which bills it
    /// no more (raised by Billing's Pre-load). The value names the rules.
    /// </summary>
    public const string CoverageLeftOnRule = "coverage-left-on-rule";

    /// <summary>
    /// The SISJURI Caso corrects its fixed fee (<c>TIPOCORRECAO</c> I or T) but the terms can't be computed: no index or conversion table
    /// (or one not brought over), no correction periodicity, or no base date. Brought over without correction (raised by Billing's
    /// Pre-load, billing-methods-m3b.md §6.1). The value lists the legacy columns.
    /// </summary>
    public const string CorrectionTermsIncomplete = "correction-terms-incomplete";

    /// <summary>
    /// The SISJURI Caso corrects its fixed fee more often than every 12 months (<c>PERCORRECAO</c> 1-11): kept, but Law 10.192/2001 art. 2
    /// §1 voids it in Brazilian contracts, so the firm checks the contract (raised by Billing's Pre-load, billing-methods-m3b.md §3.3.1).
    /// </summary>
    public const string CorrectionPeriodicityUnderAYear = "correction-periodicity-under-a-year";

    /// <summary>
    /// A SISJURI fixed-fee term the platform can't keep as it is: a billing periodicity (<c>PERCOBFIXO</c>) outside 1-120 months or a base
    /// value (<c>VALORBASE</c>) not above zero (left blank), or an invoice description (<c>DESCRICAORELAT</c>, up to 2000 characters) longer
    /// than the arrangement's 200 (the first 200 kept). Raised by Billing's Pre-load, billing-methods-m3b.md §6.1; the value lists the columns.
    /// </summary>
    public const string FixedTermsInvalid = "fixed-terms-invalid";

    /// <summary>
    /// A Payor of the SISJURI Caso has a billing office of its own (<c>SSJR.CAD_MULTIPAYER_PASTA.ORGNCODIG</c>) other than the Caso's
    /// (<c>PASTA.ORGNCODIG</c>): SISJURI numbered that Payor's invoice in the Payor's office series (<c>pd_multipayer</c>), while here every
    /// Draft Invoice of a Pre-bill is numbered in the Pre-bill's office, since a per-Payor billing office isn't built yet (raised by Billing's
    /// Pre-load, docs/specs/billing-arrangements.md §8; informational unless the owner makes it hold the Cutover). The value lists each such
    /// Payor's legacy address and office number.
    /// </summary>
    public const string PayorBillingOfficeDiffers = "payor-billing-office-differs";

    /// <summary>The Matter issues Billing's Pre-load step raises and owns: Legal's step never resolves them.</summary>
    public static IReadOnlyList<string> RaisedByBillingPreload { get; } =
        [CoverageConflict, ArrangementCreated, PayorSharesNot100, PayorNotMigrated, PayorSuggestedDiscountNotApplied, PayorSuggestedTermsNotApplied,
         MemberDiffers, PayorRepeated, InvoiceCopyNotMigrated, MatterDiscountInvalid, GroupMemberOwnPayors, GroupMotherNotMigrated, LegacyRuleNotApplied, CoverageLeftOnRule, MethodTermsInvalid,
            CorrectionTermsIncomplete, CorrectionPeriodicityUnderAYear, FixedTermsInvalid, PayorBillingOfficeDiffers];
}
