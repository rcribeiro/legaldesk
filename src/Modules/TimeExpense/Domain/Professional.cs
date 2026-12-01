using System.Text.Json.Nodes;
using LegalDesk.Platform.Tenancy.Contracts;

namespace LegalDesk.Modules.TimeExpense.Domain;

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<ProfessionalStatus>))]
public enum ProfessionalStatus
{
    Active,
    Inactive,
}

/// <summary>
/// A role of a Person: someone who works for the Tenant and whose time is recorded (glossary: Professional, ADR-0033).
/// The Person (name, CPF, e-mail) lives in Legal and is referenced by id. What classifies a month's work (Category, partner,
/// expected hours per day) is kept as monthly Professional Periods.
/// </summary>
public sealed class Professional : IVersioned
{
    public const int InitialsMaxLength = 10;
    public const int DisplayNameMaxLength = 50;
    public const int BarNumberMaxLength = 20;
    public const int LoginMaxLength = 100;

    private readonly List<ProfessionalPeriod> _periods = [];

    private Professional()
    {
        Initials = CreatedBy = UpdatedBy = "";
        CustomFields = [];
    }

    public Guid Id { get; private set; }

    /// <summary>The Person this Professional is (Legal's <c>person</c>; cross-module foreign key, ADR-0031).</summary>
    public Guid PersonId { get; private set; }

    /// <summary>Short initials used in lists and narratives (LegalDesk 12 <c>SIGLA</c>), upper case; unique per Tenant.</summary>
    public string Initials { get; private set; }

    /// <summary>The name lists show instead of the Person's full name, when set (LegalDesk 12 <c>APELIDO</c>).</summary>
    public string? DisplayName { get; private set; }

    /// <summary>Bar registration (OAB in Brazil), as written.</summary>
    public string? BarNumber { get; private set; }

    /// <summary>A non-partner who may review pre-bills or be responsible for a Matter (LegalDesk 12 <c>REVISOR</c>).</summary>
    public bool Reviewer { get; private set; }

    public DateOnly StartedOn { get; private set; }

    /// <summary>Set while Inactive: the last day the Professional worked for the Tenant.</summary>
    public DateOnly? LeftOn { get; private set; }

    public ProfessionalStatus Status { get; private set; }

    /// <summary>The sign-in user name (Keycloak <c>preferred_username</c>) of the User this Professional is; unique when set.</summary>
    public string? Login { get; private set; }

    public string? Notes { get; private set; }

    /// <summary>Custom Field values by key (jsonb), validated against the published configuration (ADR-0019).</summary>
    public JsonObject CustomFields { get; private set; }

    /// <summary>The Professional Periods, oldest first. Never empty.</summary>
    public IReadOnlyList<ProfessionalPeriod> Periods
    {
        get
        {
            Order();
            return _periods;
        }
    }

    /// <summary>Where a migrated row came from (ADR-0016), e.g. <c>ldesk.cad_profissional</c>; null for rows created here.</summary>
    public string? LegacySource { get; private set; }

    /// <summary>The legacy primary key; with <see cref="LegacySource"/> it makes the Pre-load re-runnable.</summary>
    public string? LegacyId { get; private set; }

    public string CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string UpdatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Open Data Issues of this record (ADR-0028), kept up to date by the Data Issues module, for list filters.</summary>
    public int OpenDataIssues { get; private set; }

    /// <summary>Optimistic concurrency (ADR-0026): checked on update, incremented on every save.</summary>
    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    public static Professional Create(Guid personId, ProfessionalData data, PeriodValues values, string user, DateTimeOffset now)
    {
        var professional = new Professional
        {
            Id = Guid.CreateVersion7(now),
            PersonId = personId,
            Status = ProfessionalStatus.Active,
            CreatedBy = user,
            CreatedAt = now,
        };
        professional.Apply(data, user, now);
        professional._periods.Add(new ProfessionalPeriod(Guid.CreateVersion7(now), Month(data.StartedOn), values));
        return professional;
    }

    /// <summary>
    /// Saves the edited fields and, when <paramref name="values"/> differ from the period in effect in
    /// <paramref name="effectiveFrom"/>'s month, applies them from that month onward: later periods are replaced (ADR-0033).
    /// Values equal to that month's leave the periods as they are, so editing other fields never drops a scheduled change.
    /// </summary>
    public void Update(ProfessionalData data, PeriodValues values, DateOnly effectiveFrom, string user, DateTimeOffset now)
    {
        Apply(data, user, now);
        Order();
        var first = _periods[0];
        if (first.StartsOn > Month(StartedOn))
        {
            first.MoveStart(Month(StartedOn)); // the first period starts no later than the start month
        }

        var from = Month(effectiveFrom);
        if (PeriodFor(from).Values == values)
        {
            return;
        }

        _periods.RemoveAll(p => p.StartsOn > from);
        if (_periods.FirstOrDefault(p => p.StartsOn == from) is { } same)
        {
            same.Set(values);
        }
        else
        {
            _periods.Add(new ProfessionalPeriod(Guid.CreateVersion7(now), from, values));
        }

        Collapse();
    }

    /// <summary>Saves the fields that are not versioned by month; the periods stay as they are (ADR-0033).</summary>
    public void UpdateFields(ProfessionalData data, string user, DateTimeOffset now)
    {
        Apply(data, user, now);
        Order();
        if (_periods[0].StartsOn > Month(StartedOn))
        {
            _periods[0].MoveStart(Month(StartedOn)); // the first period starts no later than the start month
        }
    }

    /// <summary>The period in effect in <paramref name="date"/>'s month: the latest one starting on or before it.</summary>
    public ProfessionalPeriod PeriodFor(DateOnly date)
    {
        var month = Month(date);
        Order();
        return _periods.LastOrDefault(p => p.StartsOn <= month) ?? _periods[0];
    }

    public StatusChange Deactivate(DateOnly leftOn, string reason, string user, DateTimeOffset now)
    {
        if (Status == ProfessionalStatus.Inactive)
        {
            throw new DomainException("already-inactive", "The Professional is already inactive.");
        }

        var change = StatusChange.For(Id, StatusChangeKind.Deactivated, reason, user, now);
        Status = ProfessionalStatus.Inactive;
        LeftOn = leftOn;
        Touch(user, now);
        return change;
    }

    public StatusChange Reactivate(string reason, string user, DateTimeOffset now)
    {
        if (Status == ProfessionalStatus.Active)
        {
            throw new DomainException("already-active", "The Professional is already active.");
        }

        var change = StatusChange.For(Id, StatusChangeKind.Reactivated, reason, user, now);
        Status = ProfessionalStatus.Active;
        LeftOn = null;
        Touch(user, now);
        return change;
    }

    /// <summary>The Professional becomes a role of the kept Person when its Person is merged (ADR-0028).</summary>
    /// <summary>
    /// Corrects the Office and Practice Group of one period (e.g. a migrated month without them), without touching its other
    /// values or any later period, and records it (owner, 2026-12-01). Returns the record of the correction.
    /// </summary>
    public StatusChange CorrectPeriod(Guid periodId, Guid officeId, Guid practiceGroupId, string reason, string user, DateTimeOffset now)
    {
        var period = _periods.FirstOrDefault(p => p.Id == periodId) ?? throw new DomainException("period-not-found", "This period does not exist.");
        var change = StatusChange.For(Id, StatusChangeKind.PeriodCorrected, $"{period.StartsOn:yyyy-MM}: {reason.Trim()}", user, now);
        period.SetReferences(officeId, practiceGroupId);
        Touch(user, now);
        return change;
    }

    internal void MoveTo(Guid personId, string user, DateTimeOffset now)
    {
        PersonId = personId;
        Touch(user, now);
    }

    /// <summary>Pre-load rerun: the fields only, leaving the periods to <see cref="ApplyLegacyState"/> so they keep their ids.</summary>
    internal void ApplyLegacyData(ProfessionalData data, string user, DateTimeOffset now) => Apply(data, user, now);

    internal void SetLegacyKey(string source, string id)
    {
        LegacySource = source;
        LegacyId = id;
    }

    /// <summary>
    /// Pre-load only: the Person, status and periods as the legacy system has them (ADR-0017). Periods keep their ids when a
    /// period with the same start already exists, so a rerun updates instead of recreating them.
    /// </summary>
    internal void ApplyLegacyState(Guid personId, ProfessionalStatus status, DateOnly? leftOn, IReadOnlyList<(DateOnly StartsOn, PeriodValues Values)> periods, DateTimeOffset now)
    {
        PersonId = personId;
        Status = status;
        LeftOn = status == ProfessionalStatus.Inactive ? leftOn : null;
        var byStart = _periods.ToDictionary(p => p.StartsOn);
        _periods.Clear();
        foreach (var (startsOn, values) in periods.OrderBy(p => p.StartsOn))
        {
            var period = byStart.TryGetValue(Month(startsOn), out var existing) ? existing : new ProfessionalPeriod(Guid.CreateVersion7(now), Month(startsOn), values);
            period.Set(values);
            _periods.Add(period);
        }

        Collapse();
    }

    /// <summary>The first day of <paramref name="date"/>'s month: periods start on month boundaries.</summary>
    public static DateOnly Month(DateOnly date) => new(date.Year, date.Month, 1);

    private void Apply(ProfessionalData data, string user, DateTimeOffset now)
    {
        Initials = data.Initials.Trim().ToUpperInvariant(); // as LegalDesk 12 stores them (ProfissionalViewsController uppercases)
        DisplayName = Blank(data.DisplayName);
        BarNumber = Blank(data.BarNumber);
        Reviewer = data.Reviewer;
        StartedOn = data.StartedOn;
        Login = NormalizeLogin(data.Login);
        Notes = Blank(data.Notes);
        CustomFields = data.CustomFields?.DeepClone().AsObject() ?? [];
        Touch(user, now);
    }

    /// <summary>
    /// Sorts the periods by start. EF loads an owned collection in key order, not by month, and every rule here reads them
    /// oldest first.
    /// </summary>
    private void Order() => _periods.Sort((a, b) => a.StartsOn.CompareTo(b.StartsOn));

    /// <summary>Merges consecutive periods with the same values: a period exists only where something changed.</summary>
    private void Collapse()
    {
        Order();
        for (var i = _periods.Count - 1; i > 0; i--)
        {
            if (_periods[i].Values == _periods[i - 1].Values)
            {
                _periods.RemoveAt(i);
            }
        }
    }

    private void Touch(string user, DateTimeOffset now)
    {
        UpdatedBy = user;
        UpdatedAt = now;
    }

    /// <summary>Keycloak user names are lower case; stored that way so the sign-in matches.</summary>
    public static string? NormalizeLogin(string? login) => string.IsNullOrWhiteSpace(login) ? null : login.Trim().ToLowerInvariant();

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>
/// From <see cref="StartsOn"/> (the first day of a month) until the next period starts, the values that classify the
/// Professional's work (glossary: Professional Period): Category, partner flag, hours per day, Office and Practice Group
/// (ADR-0033; docs/specs/pilot-fields.md §3).
/// </summary>
public sealed class ProfessionalPeriod
{
    private ProfessionalPeriod()
    {
    }

    internal ProfessionalPeriod(Guid id, DateOnly startsOn, PeriodValues values)
    {
        Id = id;
        StartsOn = startsOn;
        Set(values);
    }

    public Guid Id { get; private set; }
    public DateOnly StartsOn { get; private set; }
    public Guid CategoryId { get; private set; }
    public bool Partner { get; private set; }

    /// <summary>Expected hours per working day, 0 to 24, two decimals.</summary>
    public decimal DailyHours { get; private set; }

    /// <summary>The home Office that month (a Legal Reference List; cross-module foreign key, ADR-0031).</summary>
    public Guid? OfficeId { get; private set; }

    /// <summary>The Practice Group that month (a Legal Reference List; cross-module foreign key, ADR-0031).</summary>
    public Guid? PracticeGroupId { get; private set; }

    public PeriodValues Values => new(CategoryId, Partner, DailyHours, OfficeId, PracticeGroupId);

    internal void Set(PeriodValues values)
    {
        CategoryId = values.CategoryId;
        Partner = values.Partner;
        DailyHours = values.DailyHours;
        OfficeId = values.OfficeId;
        PracticeGroupId = values.PracticeGroupId;
    }

    internal void MoveStart(DateOnly startsOn) => StartsOn = startsOn;

    /// <summary>Corrects only the Office and Practice Group; Category, partner flag and hours stay as they are.</summary>
    internal void SetReferences(Guid officeId, Guid practiceGroupId)
    {
        OfficeId = officeId;
        PracticeGroupId = practiceGroupId;
    }
}

/// <summary>What a Professional Period carries.</summary>
public sealed record PeriodValues(Guid CategoryId, bool Partner, decimal DailyHours, Guid? OfficeId = null, Guid? PracticeGroupId = null);

/// <summary>A Professional's fields that are not versioned by month.</summary>
public sealed record ProfessionalData(
    string Initials,
    string? DisplayName,
    string? BarNumber,
    bool Reviewer,
    DateOnly StartedOn,
    string? Login,
    string? Notes,
    JsonObject? CustomFields);
