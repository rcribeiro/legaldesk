using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Application.Prebills;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// What a User without <c>billing.view-amounts</c> sees of a Pre-bill's JSON fields (docs/specs/prebill-emission.md §3.11): an
/// instalment line's number, reference and description, never its base or corrected value; an event's counts and state names,
/// never the "values changed" difference. Allow-lists, so a field added later stays hidden until it is named.
/// </summary>
public sealed class PrebillAmountGateTests
{
    [Fact]
    public void An_instalment_line_keeps_its_number_reference_and_description_and_drops_its_values()
    {
        const string stored = """{"number":3,"reference":"2026-11-01/2026-11-30","baseValue":5000.00,"CorrectedValue":5100.00,"Description":"Parcela mensal","future":1}""";
        var shown = JsonNode.Parse(PrebillService.InstalmentFor(stored, amounts: false)!)!.AsObject();
        Assert.Equal(["number", "reference", "description"], shown.Select(p => p.Key)); // old PascalCase keys read in camelCase
        Assert.Equal(["number", "reference", "baseValue", "correctedValue", "description", "future"],
            JsonNode.Parse(PrebillService.InstalmentFor(stored, amounts: true)!)!.AsObject().Select(p => p.Key));
        Assert.Null(PrebillService.InstalmentFor(null, amounts: false));
        Assert.Null(PrebillService.InstalmentFor("not json", amounts: false));
    }

    [Fact]
    public void An_events_detail_keeps_counts_and_states_and_drops_the_values_changed_amounts()
    {
        var valuesChanged = JsonNode.Parse(PrebillService.Gate("""{"before":-40.00,"after":-55.10,"lines":2}""", PrebillService.EventDetailWithoutAmounts)!)!.AsObject();
        Assert.Equal(["lines"], valuesChanged.Select(p => p.Key));

        var canceled = JsonNode.Parse(PrebillService.Gate("""{"before":"InReview","after":"Canceled","released":3,"instalments":1}""", PrebillService.EventDetailWithoutAmounts)!)!.AsObject();
        Assert.Equal("Canceled", (string)canceled["after"]!);
        Assert.Equal(3, (int)canceled["released"]!);

        var generated = JsonNode.Parse(PrebillService.Gate("""{"batch":7,"matters":1,"lines":2,"minutes":120,"total":100.00}""", PrebillService.EventDetailWithoutAmounts)!)!.AsObject();
        Assert.Null(generated["total"]);
        Assert.Equal(120, (int)generated["minutes"]!);
    }
}
