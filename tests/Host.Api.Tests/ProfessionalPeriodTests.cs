using LegalDesk.Modules.TimeExpense.Domain;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Monthly Professional Periods (glossary; ADR-0033): which values apply to a month, and how an edit changes them.</summary>
public sealed class ProfessionalPeriodTests
{
    private static readonly Guid Associate = Guid.NewGuid();
    private static readonly Guid Senior = Guid.NewGuid();
    private static readonly Guid Partner = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

    private static ProfessionalData Data(DateOnly startedOn) => new("AF", null, null, false, startedOn, null, null, null);

    private static Professional Started(DateOnly startedOn) =>
        Professional.Create(Guid.NewGuid(), Data(startedOn), new PeriodValues(Associate, false, 8m), "test", Now);

    private static IEnumerable<(DateOnly, Guid)> Periods(Professional p) => p.Periods.Select(x => (x.StartsOn, x.CategoryId));

    [Fact]
    public void A_month_takes_the_latest_period_starting_on_or_before_it()
    {
        var p = Started(new DateOnly(2024, 3, 10));
        p.Update(Data(new DateOnly(2024, 3, 10)), new PeriodValues(Senior, false, 8m), new DateOnly(2025, 7, 15), "test", Now);

        Assert.Equal([(new DateOnly(2024, 3, 1), Associate), (new DateOnly(2025, 7, 1), Senior)], Periods(p));
        Assert.Equal(Associate, p.PeriodFor(new DateOnly(2025, 6, 30)).CategoryId);
        Assert.Equal(Senior, p.PeriodFor(new DateOnly(2025, 7, 1)).CategoryId);
        Assert.Equal(Associate, p.PeriodFor(new DateOnly(2020, 1, 1)).CategoryId); // before the first period: the first one
    }

    [Fact]
    public void An_edit_applies_from_its_month_onward_and_equal_neighbours_merge()
    {
        var p = Started(new DateOnly(2024, 1, 2));
        p.Update(Data(new DateOnly(2024, 1, 2)), new PeriodValues(Senior, false, 8m), new DateOnly(2025, 1, 1), "test", Now);
        p.Update(Data(new DateOnly(2024, 1, 2)), new PeriodValues(Partner, true, 6m), new DateOnly(2026, 1, 1), "test", Now);

        // From mid-2024 onward: the 2025 and 2026 periods are replaced.
        p.Update(Data(new DateOnly(2024, 1, 2)), new PeriodValues(Senior, false, 8m), new DateOnly(2024, 6, 1), "test", Now);
        Assert.Equal([(new DateOnly(2024, 1, 1), Associate), (new DateOnly(2024, 6, 1), Senior)], Periods(p));

        // Back to the first values from June: the June period equals May's and merges away.
        p.Update(Data(new DateOnly(2024, 1, 2)), new PeriodValues(Associate, false, 8m), new DateOnly(2024, 6, 1), "test", Now);
        Assert.Equal([(new DateOnly(2024, 1, 1), Associate)], Periods(p));
    }

    [Fact]
    public void Saving_this_months_values_keeps_a_scheduled_change()
    {
        var p = Started(new DateOnly(2024, 1, 2));
        p.Update(Data(new DateOnly(2024, 1, 2)), new PeriodValues(Senior, false, 8m), new DateOnly(2027, 1, 1), "test", Now);
        p.Update(Data(new DateOnly(2024, 1, 2)) with { DisplayName = "Ana" }, new PeriodValues(Associate, false, 8m), new DateOnly(2026, 11, 1), "test", Now);

        Assert.Equal([(new DateOnly(2024, 1, 1), Associate), (new DateOnly(2027, 1, 1), Senior)], Periods(p));
        Assert.Equal("Ana", p.DisplayName);
    }

    [Fact]
    public void An_earlier_start_date_moves_the_first_period_back()
    {
        var p = Started(new DateOnly(2024, 5, 20));
        p.Update(Data(new DateOnly(2023, 11, 6)), new PeriodValues(Associate, false, 8m), new DateOnly(2026, 11, 1), "test", Now);

        Assert.Equal([(new DateOnly(2023, 11, 1), Associate)], Periods(p));
    }

    [Fact]
    public void Status_changes_need_a_reason_and_clear_the_end_date_on_reactivation()
    {
        var p = Started(new DateOnly(2024, 1, 2));
        Assert.Equal("reason-required", Assert.Throws<DomainException>(() => p.Deactivate(new DateOnly(2026, 1, 31), " ", "test", Now)).Code);
        Assert.Equal(ProfessionalStatus.Active, p.Status); // nothing changed by a refused deactivation

        var change = p.Deactivate(new DateOnly(2026, 1, 31), "Saiu", "test", Now);
        Assert.Equal((StatusChangeKind.Deactivated, ProfessionalStatus.Inactive, new DateOnly(2026, 1, 31)), (change.Kind, p.Status, p.LeftOn!.Value));
        p.Reactivate("Voltou", "test", Now);
        Assert.Equal((ProfessionalStatus.Active, (DateOnly?)null), (p.Status, p.LeftOn));
    }
}
