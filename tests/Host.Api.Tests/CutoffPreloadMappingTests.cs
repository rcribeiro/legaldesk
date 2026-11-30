using LegalDesk.Modules.TimeExpense.Preload;

namespace LegalDesk.Host.Api.Tests;

/// <summary>LegalDesk 12's PERIODO_CORTE_* preferences as Cut-off settings (docs/specs/timesheet-policies.md, "Pre-load").</summary>
public sealed class CutoffPreloadMappingTests
{
    private static (Dictionary<string, string> Values, List<(string Code, string Preference)> Warnings) Map(params (string Name, string? Value)[] preferences)
    {
        var (values, warnings) = CutoffSettingsPreload.Map(preferences.ToDictionary(p => p.Name, p => p.Value));
        return (values.ToDictionary(v => v.Key, v => v.Value.GetRawText()), warnings);
    }

    [Fact]
    public void The_legacy_defaults_monthly_and_weekly_on_Monday_map_with_their_tolerances()
    {
        // LegalDesk 12's seed: monthly S, weekly SEG, tolerances 0/12:00 (Dados Oficiais.sql:5941, 5953, 5959, 6033).
        var (values, warnings) = Map(("PERIODO_CORTE_MENSAL", "S"), ("PERIODO_CORTE_SEMANAL", "SEG"), ("PERIODO_CORTE_TOLERANCIA", "0/12:00"),
            ("PERIODO_CORTE_TOLERANCIA_SEMANAL", "0/12:00"), ("PERIODO_CORTE_DATA", ""), ("PERIODO_CORTE_N_DIAS", ""));
        Assert.Equal("true", values["timeExpense.cutoff.monthly"]);
        Assert.Equal("0", values["timeExpense.cutoff.monthlyToleranceDays"]);
        Assert.Equal("\"12:00\"", values["timeExpense.cutoff.monthlyToleranceTime"]); // kept, ignored with 0 days as in LegalDesk 12
        Assert.Equal("\"monday\"", values["timeExpense.cutoff.weekly"]);
        Assert.Equal("0", values["timeExpense.cutoff.weeklyToleranceDays"]); // counted from the closing weekday, as LegalDesk 12
        Assert.Equal("\"12:00\"", values["timeExpense.cutoff.weeklyToleranceTime"]);
        Assert.Equal("null", values["timeExpense.cutoff.dayOfMonth"]);
        Assert.Equal("null", values["timeExpense.cutoff.rollingBusinessDays"]);
        Assert.Equal("false", values["timeExpense.cutoff.semiMonthly"]);
        // The seed's CORTE_FLUXO_REVISAO is empty: no Grace Window there; here it lasts until the end of the rejection day.
        Assert.Equal("0", values["timeExpense.rejectedGraceDays"]);
        Assert.Equal([("rejected-grace-off", "CORTE_FLUXO_REVISAO")], warnings);
    }

    [Fact]
    public void Day_of_month_and_rolling_map_and_values_LegalDesk_12_ignores_turn_the_kind_off()
    {
        var (values, warnings) = Map(("PERIODO_CORTE_MENSAL", "N"), ("PERIODO_CORTE_DATA", "25"), ("PERIODO_CORTE_TOLERANCIA", "2/18:30"),
            ("PERIODO_CORTE_N_DIAS", "3"), ("PERIODO_CORTE_N_DIAS_BLOQUEIO_POR_LACUNAS", "S"), ("PERIODO_CORTE_SEMANAL", "N"));
        Assert.Equal("false", values["timeExpense.cutoff.monthly"]);
        Assert.Equal("null", values["timeExpense.cutoff.monthlyToleranceDays"]);
        Assert.Equal("25", values["timeExpense.cutoff.dayOfMonth"]);
        Assert.Equal("2", values["timeExpense.cutoff.dayOfMonthToleranceDays"]);
        Assert.Equal("\"18:30\"", values["timeExpense.cutoff.dayOfMonthToleranceTime"]);
        Assert.Equal("3", values["timeExpense.cutoff.rollingBusinessDays"]);
        Assert.Equal("null", values["timeExpense.cutoff.weekly"]);
        Assert.Equal([("cutoff-incomplete-days-later", "PERIODO_CORTE_N_DIAS_BLOQUEIO_POR_LACUNAS"), ("rejected-grace-off", "CORTE_FLUXO_REVISAO")], warnings);

        // A day of 0 is ignored by LegalDesk 12; text it can't read is reported and the kind stays off.
        Assert.Equal("null", Map(("PERIODO_CORTE_DATA", "0")).Values["timeExpense.cutoff.dayOfMonth"]);
        var bad = Map(("PERIODO_CORTE_DATA", "quinze"), ("PERIODO_CORTE_SEMANAL", "XYZ"), ("PERIODO_CORTE_N_DIAS", "90"),
            ("PERIODO_CORTE_MENSAL", "S"), ("PERIODO_CORTE_TOLERANCIA", "dois dias"), ("CORTE_FLUXO_REVISAO", "dois"));
        Assert.Equal(["PERIODO_CORTE_TOLERANCIA", "PERIODO_CORTE_DATA", "PERIODO_CORTE_SEMANAL", "PERIODO_CORTE_N_DIAS", "CORTE_FLUXO_REVISAO"], bad.Warnings.Select(w => w.Preference));
        Assert.All(bad.Warnings, w => Assert.Equal("cutoff-not-mapped", w.Code));
        Assert.Equal("true", bad.Values["timeExpense.cutoff.monthly"]); // on, with no tolerance
        Assert.Equal("null", bad.Values["timeExpense.cutoff.weekly"]);
    }

    [Fact]
    public void The_grace_for_rejected_entries_maps_and_the_monthly_close_now_has_it_too()
    {
        // CORTE_FLUXO_REVISAO (Dados Oficiais.sql:6014): N business days; LegalDesk 12 skipped it in the monthly close.
        var (values, warnings) = Map(("PERIODO_CORTE_MENSAL", "S"), ("CORTE_FLUXO_REVISAO", "3"));
        Assert.Equal("3", values["timeExpense.rejectedGraceDays"]);
        Assert.Equal([("cutoff-monthly-grace", "CORTE_FLUXO_REVISAO")], warnings);
        Assert.Equal("0", Map(("CORTE_FLUXO_REVISAO", "0")).Values["timeExpense.rejectedGraceDays"]);
        Assert.Empty(Map(("CORTE_FLUXO_REVISAO", "0")).Warnings);
        Assert.Equal([("rejected-grace-off", "CORTE_FLUXO_REVISAO")], Map(("CORTE_FLUXO_REVISAO", "N")).Warnings);
    }
}
