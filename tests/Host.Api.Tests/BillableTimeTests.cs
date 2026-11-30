using LegalDesk.Modules.TimeExpense.Domain;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Billable Time on a Time Entry (ADR-0053 §1; docs/specs/time-review-by-matter.md §3.2, Acceptance Examples 1–3). The billing
/// action that sets it ships with the Billing Review (plan step 5); these are the rules it will call. Synthetic data only.
/// </summary>
public sealed class BillableTimeTests
{
    private const int Increment = 10;
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 12, 0, 0, TimeSpan.FromHours(-3));
    private static readonly Guid Bruno = Guid.CreateVersion7(), Matter = Guid.CreateVersion7(), Research = Guid.CreateVersion7();

    private static TimeEntryData Data(int minutes, string narrative = "Pesquisa fictícia") =>
        new(Bruno, Matter, Research, new DateOnly(2026, 11, 20), minutes, narrative, null, true);

    [Fact]
    public void Billable_time_follows_the_worked_time_until_it_is_set() // Example 1
    {
        var entry = TimeEntry.Create(Data(70), "bruno.lawyer", Now);
        Assert.Equal((70, (int?)null, 70), (entry.WorkedMinutes, entry.BillableMinutesSet, entry.BillableMinutes));

        entry.Update(Data(100), "bruno.lawyer", Now);
        Assert.Equal((100, 100), (entry.WorkedMinutes, entry.BillableMinutes));
    }

    [Fact]
    public void A_cut_rounds_up_and_stays_when_the_worked_time_changes() // Example 2, the rule without the action
    {
        var entry = TimeEntry.Create(Data(100), "bruno.lawyer", Now);
        entry.SetBillableMinutes(45, Increment, "carla.partner", Now);
        Assert.Equal((100, (int?)50, 50), (entry.WorkedMinutes, entry.BillableMinutesSet, entry.BillableMinutes));

        entry.Update(Data(120), "bruno.lawyer", Now);
        Assert.Equal((120, 50), (entry.WorkedMinutes, entry.BillableMinutes));
    }

    [Fact]
    public void Billable_time_may_exceed_the_worked_time_within_one_day_and_null_follows_again() // Example 3
    {
        var entry = TimeEntry.Create(Data(120), "bruno.lawyer", Now);
        entry.SetBillableMinutes(150, Increment, "carla.partner", Now);
        Assert.Equal(150, entry.BillableMinutes);
        Assert.True(entry.BillableMinutes > entry.WorkedMinutes); // "acima do trabalhado"

        Assert.Equal("out-of-range", Assert.Throws<DomainException>(() => entry.SetBillableMinutes(1450, Increment, "carla.partner", Now)).Code);
        Assert.Equal("out-of-range", Assert.Throws<DomainException>(() => entry.SetBillableMinutes(-10, Increment, "carla.partner", Now)).Code);
        Assert.Equal(150, entry.BillableMinutes); // a refused value changes nothing

        entry.SetBillableMinutes(null, Increment, "carla.partner", Now);
        Assert.Equal(((int?)null, 120), (entry.BillableMinutesSet, entry.BillableMinutes));
    }

    [Fact]
    public void Zero_bills_nothing_and_the_worked_time_sets_it_explicitly()
    {
        var entry = TimeEntry.Create(Data(60), "bruno.lawyer", Now);
        entry.SetBillableMinutes(0, Increment, "carla.partner", Now);
        Assert.Equal(((int?)0, 0), (entry.BillableMinutesSet, entry.BillableMinutes));

        // Sending the worked time stops following it: a later correction of the worked time doesn't move it.
        entry.SetBillableMinutes(60, Increment, "carla.partner", Now);
        entry.Update(Data(90), "bruno.lawyer", Now);
        Assert.Equal((90, 60), (entry.WorkedMinutes, entry.BillableMinutes));
    }

    [Fact]
    public void A_move_to_another_Matter_clears_it_and_a_new_day_keeps_it() // owner, 2026-12-01
    {
        var entry = TimeEntry.Create(Data(120), "bruno.lawyer", Now);
        entry.SetBillableMinutes(90, Increment, "carla.partner", Now);

        entry.Update(Data(120) with { WorkedOn = new DateOnly(2026, 11, 21) }, "bruno.lawyer", Now);
        Assert.Equal(90, entry.BillableMinutesSet);

        entry.Update(Data(120) with { MatterId = Guid.CreateVersion7() }, "bruno.lawyer", Now);
        Assert.Equal(((int?)null, 120), (entry.BillableMinutesSet, entry.BillableMinutes));
    }

    [Fact]
    public void A_locked_entry_keeps_its_billable_time()
    {
        var entry = TimeEntry.FromLegacy("ldesk.fat_timesheet", "ts-1", Now);
        entry.ApplyLegacy(Data(60), Bruno, BillingStatus.Billed, reviewed: false, onPreBill: false, Now, billableMinutes: 40);
        Assert.Equal(40, entry.BillableMinutes);
        Assert.Equal("entry-locked", Assert.Throws<DomainException>(() => entry.SetBillableMinutes(30, Increment, "carla.partner", Now)).Code);
    }
}
