using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Tenancy.Contracts;

/// <summary>
/// The Item Stage (glossary; ADR-0057 §7, docs/specs/prebill-review.md §4 "Set-based emission"): a transaction-scoped table of item ids
/// and routing columns, through which one module hands a set of its records to another without either reading the other's tables. Time
/// &amp; Expense fills it with the entries a Pre-bill unit bills (<c>IPrebillItems.StageAsync</c>), Billing aggregates and inserts its lines
/// from it and Time &amp; Expense links the staged entries (<c>LinkStagedAsync</c>), all in the unit's transaction and set-based, so no
/// line ever enters the worker's memory. The id is the primary key: an entry staged twice fails the unit at once, never bills twice.
/// <para>
/// PostgreSQL: <c>CREATE TEMP TABLE … ON COMMIT DROP</c> at the start of the transaction (<see cref="BeginAsync"/>), private to the
/// session. Oracle: a global temporary table <c>ON COMMIT DELETE ROWS</c>, created in each Tenant schema by Time &amp; Expense's Oracle
/// migration (<see cref="OracleDdl"/>); its rows are private to the transaction. Statistics: <see cref="AnalyzeAsync"/> on PostgreSQL;
/// Oracle samples dynamically.
/// </para>
/// </summary>
public static class ItemStage
{
    /// <summary>The columns, in the order <c>INSERT INTO item_stage (…)</c> lists them.</summary>
    public const string Columns = "id, item_version, matter_id, worked_on, worked_month, professional_id, billed_as_id, billable_minutes, approval_status, review_status, deferred, worked_minutes, activity_type_id, productive_minutes";

    private const string PostgreSqlDdl =
        "CREATE TEMP TABLE IF NOT EXISTS item_stage (id uuid PRIMARY KEY, item_version integer NOT NULL, matter_id uuid NOT NULL, worked_on date NOT NULL, worked_month date NOT NULL, "
        + "professional_id uuid NOT NULL, billed_as_id uuid NOT NULL, billable_minutes integer NOT NULL, approval_status varchar(10) NOT NULL, "
        + "review_status varchar(10) NOT NULL, deferred boolean NOT NULL, rounding_period date NULL, worked_minutes integer NULL, "
        + "activity_type_id uuid NULL, productive_minutes integer NULL) ON COMMIT DROP";

    /// <summary>
    /// The Oracle global temporary table, created once per Tenant schema by a migration. Days are <c>NVARCHAR2(10)</c> (<c>yyyy-MM-dd</c>),
    /// as the platform stores a <see cref="DateOnly"/> on Oracle.
    /// </summary>
    public const string OracleDdl =
        "CREATE GLOBAL TEMPORARY TABLE ITEM_STAGE (ID RAW(16) NOT NULL, ITEM_VERSION NUMBER(10) NOT NULL, MATTER_ID RAW(16) NOT NULL, WORKED_ON NVARCHAR2(10) NOT NULL, "
        + "WORKED_MONTH NVARCHAR2(10) NOT NULL, PROFESSIONAL_ID RAW(16) NOT NULL, BILLED_AS_ID RAW(16) NOT NULL, BILLABLE_MINUTES NUMBER(10) NOT NULL, "
        + "APPROVAL_STATUS NVARCHAR2(10) NOT NULL, REVIEW_STATUS NVARCHAR2(10) NOT NULL, DEFERRED NUMBER(1) NOT NULL, ROUNDING_PERIOD NVARCHAR2(10) NULL, CONSTRAINT PK_ITEM_STAGE PRIMARY KEY (ID)) "
        + "ON COMMIT DELETE ROWS";

    /// <summary>
    /// The entry's Worked Time, which the Pre-bill line keeps for the per-Professional summary (prebill-review-ux-v2.md §3.1): added to the
    /// Oracle table by a later migration (<see cref="OracleDdl"/> stays as its first migration created it).
    /// </summary>
    public const string OracleAddWorkedMinutes = "ALTER TABLE ITEM_STAGE ADD (WORKED_MINUTES NUMBER(10) NULL)";

    /// <summary>
    /// The entry's Activity Type and Productive Time, which the Pre-bill line keeps as a read-only mirror for the entries' filter
    /// (prebill-review-ux-v2.md §11 "The Time Entry's facts", step 8b2a): added to the Oracle table by a later migration.
    /// </summary>
    public const string OracleAddFilterFacts = "ALTER TABLE ITEM_STAGE ADD (ACTIVITY_TYPE_ID RAW(16) NULL, PRODUCTIVE_MINUTES NUMBER(10) NULL)";

    /// <summary>
    /// An empty stage for this transaction: created on PostgreSQL (dropped at commit or rollback, so it is new in every transaction); on
    /// Oracle the table exists and is emptied, in case an earlier unit of the same transaction left rows (one unit per transaction in practice).
    /// </summary>
    public static async Task BeginAsync(DbContext context, CancellationToken ct)
    {
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("The Item Stage lives in a transaction.");
        }

        if (context.IsOracle())
        {
            await context.Database.ExecuteSqlRawAsync("DELETE FROM ITEM_STAGE", ct);
        }
        else
        {
            await context.Database.ExecuteSqlRawAsync(PostgreSqlDdl, ct); // new and empty: dropped at the end of every transaction
        }
    }

    /// <summary>PostgreSQL plans with real counts once the stage is filled (a temp table has no statistics until analysed).</summary>
    public static Task AnalyzeAsync(DbContext context, CancellationToken ct) =>
        context.IsOracle() ? Task.CompletedTask : context.Database.ExecuteSqlRawAsync("ANALYZE item_stage", ct);

    /// <summary>The first day of the month of a day column, in the provider's SQL (on Oracle a day is text: <c>yyyy-MM-dd</c>).</summary>
    public static string MonthOf(DbContext context, string column) =>
        context.IsOracle() ? $"SUBSTR({column}, 1, 8) || '01'" : $"CAST(date_trunc('month', {column}) AS date)";

    /// <summary>A day as a raw SQL parameter: as the platform stores it (text <c>yyyy-MM-dd</c> on Oracle, a date on PostgreSQL).</summary>
    public static object Day(DbContext context, DateOnly day) =>
        context.IsOracle() ? day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) : day;

    /// <summary>
    /// The order of a section's lines (#249's line ordinal), the same on every path, run and database: the day; then, with
    /// <paramref name="kind"/>, the lines of an item (a time entry, an instalment: <paramref name="itemKinds"/>) before the lines the
    /// unit makes (a period's adjustment, a cap's excess or draw), whose ids are new on each run, and those by kind; then the item's id
    /// as its canonical text. PostgreSQL compares a uuid in that order; Oracle stores a .NET Guid's bytes with the first three groups
    /// little-endian (<see cref="Guid.ToByteArray()"/>), so its hex is reordered to the canonical text first. .NET's
    /// <see cref="Guid.CompareTo(Guid)"/> is the same order.
    /// </summary>
    public static string LineOrder(DbContext context, string day, string id, string? kind = null, IReadOnlyCollection<string>? itemKinds = null)
    {
        var made = kind is null || itemKinds is null ? ""
            : $"CASE WHEN {kind} IN ({string.Join(", ", itemKinds.Select(k => $"'{k}'"))}) THEN 0 ELSE 1 END, CASE WHEN {kind} IN ({string.Join(", ", itemKinds.Select(k => $"'{k}'"))}) THEN NULL ELSE {kind} END, ";
        if (!context.IsOracle())
        {
            return $"{day}, {made}{id}";
        }

        var h = $"RAWTOHEX({id})";
        string Part(int start, int length) => $"SUBSTR({h}, {start}, {length})";
        return $"{day}, {made}{Part(7, 2)} || {Part(5, 2)} || {Part(3, 2)} || {Part(1, 2)} || {Part(11, 2)} || {Part(9, 2)} || {Part(15, 2)} || {Part(13, 2)} || {Part(17, 16)}";
    }

    /// <summary>A new id for an inserted row, in the provider's SQL (PostgreSQL <c>gen_random_uuid()</c>, Oracle <c>SYS_GUID()</c>).</summary>
    public static string NewId(DbContext context) => context.IsOracle() ? "SYS_GUID()" : "gen_random_uuid()";
}
