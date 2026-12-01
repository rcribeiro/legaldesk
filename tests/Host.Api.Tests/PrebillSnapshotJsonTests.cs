using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Domain;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Snapshots and instalment lines stored before 2026-12-01 mixed PascalCase keys in; they read in camelCase like new ones.</summary>
public sealed class PrebillSnapshotJsonTests
{
    [Fact]
    public void An_old_snapshot_reads_with_every_key_in_camelCase_and_the_fixed_fee_keys_renamed()
    {
        var old = JsonNode.Parse("""
            {"code":"R1","payors":[{"personId":"p","share":100}],
             "fixedFee":{"FixedCurrency":"BRL","baseValue":5000,"FixedPeriodicityMonths":1,"FixedFirstDueDate":"2026-10-05","InstalmentsNeedApproval":true}}
            """);

        var read = PrebillSnapshot.CamelCase(old)!;

        Assert.Equal(["baseValue", "currency", "firstDueDate", "instalmentsNeedApproval", "periodicityMonths"],
            read["fixedFee"]!.AsObject().Select(p => p.Key).Order(StringComparer.Ordinal));
        Assert.Equal(("R1", 100), ((string)read["code"]!, (int)read["payors"]![0]!["share"]!));
    }

    [Fact]
    public void An_old_instalment_line_reads_in_camelCase()
    {
        var read = PrebillSnapshot.CamelCase(JsonNode.Parse("""{"number":1,"baseValue":5000,"CorrectedValue":null,"Description":"Parcela"}"""))!;

        Assert.Equal(["baseValue", "correctedValue", "description", "number"], read.AsObject().Select(p => p.Key).Order(StringComparer.Ordinal));
        Assert.Equal("Parcela", (string)read["description"]!);
    }
}
