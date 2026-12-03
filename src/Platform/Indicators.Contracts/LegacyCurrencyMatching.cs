namespace LegalDesk.Platform.Indicators.Contracts;

/// <summary>
/// How the Indicators Pre-load turns each legacy currency into a Tenant currency (billing-methods-m3b.md §6.1), as pure functions: the
/// Pre-load applies them, and other modules' Readiness Scans (which save nothing) run <see cref="Predict"/> to know the ISO code each
/// legacy key will have. One code path, so the scan and the Pre-load can't drift.
/// </summary>
public static class LegacyCurrencyMatching
{
    /// <summary>The Indicators Pre-load's author on the currencies it writes; a currency last changed by anyone else is the Tenant's.</summary>
    public const string Actor = "migration";

    public const int CodeMaxLength = 10;

    /// <summary>SISJURI's currencies (read when LegalDesk 12 is not the back-office).</summary>
    public const string SisjuriSql = """
        SELECT m.codigo AS chave, m.codigo, m.sigla, m.sigla AS descricao, m.tipo, 'S' AS ativo, TO_CHAR(m.data_fim, 'YYYY-MM-DD') AS fim,
               m.moedaintegracao AS integracao
        FROM rcr.moeda m ORDER BY m.codigo
        """;

    /// <summary>LegalDesk 12's currencies (read when LegalDesk 12 is the back-office, <c>LD_BACKOFFICE = L</c>).</summary>
    public static string Ld12Sql(string schema) => $"""
        SELECT m.id_moeda AS chave, NVL(m.codigo, m.sigla) AS codigo, m.sigla, m.descricao, m.tipo, m.ativo, NULL AS fim, m.iso AS integracao
        FROM {schema}.cad_moeda m ORDER BY m.id_moeda
        """;

    /// <summary>The first licence's <c>SIS_PREFERENCIA.VALOR</c> for <c>LD_BACKOFFICE</c>, normalised (trimmed, upper case).</summary>
    public static string BackOffice(string? value) => (value ?? "").Trim().ToUpperInvariant();

    /// <summary>The legacy source the Pre-load reads: LegalDesk 12's when it is the back-office, else SISJURI's.</summary>
    public static string SourceFor(string? backOffice) => backOffice == "L" ? CurrencyLegacySources.LegalDesk12 : CurrencyLegacySources.Sisjuri;

    /// <summary>A Tenant currency as matching sees it (mutable: matching claims it and creates new ones as it goes).</summary>
    public sealed class Candidate
    {
        public required string Code { get; init; }
        public string? IsoCode { get; set; }
        public string? LegacySource { get; set; }
        public string? LegacyId { get; set; }

        /// <summary>A User changed it since: the Pre-load keeps its ISO code.</summary>
        public bool ChangedByTenant { get; init; }

        public bool Claimed => LegacyId is not null;
    }

    public enum Outcome
    {
        /// <summary>An existing Tenant currency: by legacy key, else the unclaimed one of the ISO code (by code, then ISO), else of the legacy code.</summary>
        Matched,

        /// <summary>A new currency under <see cref="Decision.NewCode"/>: the ISO code, or the legacy code when another took the ISO code or none is known.</summary>
        Created,

        /// <summary>Two legacy currencies end on one code: not migrated (Problem <c>currency-code-taken</c>).</summary>
        CodeTaken,
    }

    /// <param name="IsoShared">Created under its legacy code because another currency already has its ISO code (warning <c>currency-iso-shared</c>).</param>
    public readonly record struct Decision(Outcome Outcome, Candidate? Match, string? NewCode, bool IsoShared);

    /// <summary>What the Pre-load does with one legacy currency row (not an index row), given the Tenant's currencies so far.</summary>
    public static Decision Decide(string source, string key, string legacyCode, string? iso, IReadOnlyList<Candidate> all)
    {
        var match = all.FirstOrDefault(c => c.LegacySource == source && c.LegacyId == key);
        if (match is null && iso is not null)
        {
            match = all.FirstOrDefault(c => !c.Claimed && c.Code == iso) ?? all.FirstOrDefault(c => !c.Claimed && c.IsoCode == iso);
        }

        if (match is null && iso is null)
        {
            match = all.FirstOrDefault(c => !c.Claimed && c.Code == legacyCode);
        }

        if (match is not null)
        {
            return new(Outcome.Matched, match, null, false);
        }

        var code = iso is not null && !all.Any(c => c.Code == iso) ? iso : legacyCode;
        if (code.Length > CodeMaxLength)
        {
            code = code[..CodeMaxLength];
        }

        return all.Any(c => c.Code == code) ? new(Outcome.CodeTaken, null, code, false) : new(Outcome.Created, null, code, iso is not null && code != iso);
    }

    /// <summary>The ISO code a matched currency ends with: its own, else (unless the Tenant changed it) the legacy one.</summary>
    public static string? IsoAfterMatch(Candidate match, string? iso) => match.ChangedByTenant ? match.IsoCode : match.IsoCode ?? iso;

    /// <summary>
    /// The ISO code each legacy key will have after the Indicators Pre-load reads these rows (columns of <see cref="SisjuriSql"/> /
    /// <see cref="Ld12Sql"/>: CHAVE, CODIGO, SIGLA, TIPO, INTEGRACAO), starting from the Tenant's currencies. Null: no ISO code. A key
    /// not migrated (code taken) or an index row (TIPO I, no currency) has no entry. <paramref name="all"/> is updated as the Pre-load would.
    /// </summary>
    public static Dictionary<string, string?> Predict(
        string source, IEnumerable<(string Key, string? Code, string? Symbol, string? Type, string? Integration)> rows, List<Candidate> all)
    {
        var result = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var (key, code, symbol, type, integration) in rows)
        {
            if (string.Equals(type, "I", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var iso = LegacyCurrencyIso.For(integration, symbol);
            var decision = Decide(source, key, code ?? key, iso, all);
            switch (decision.Outcome)
            {
                case Outcome.Matched:
                    var match = decision.Match!;
                    match.IsoCode = IsoAfterMatch(match, iso);
                    (match.LegacySource, match.LegacyId) = (source, key);
                    result[key] = match.IsoCode;
                    break;
                case Outcome.Created:
                    all.Add(new Candidate { Code = decision.NewCode!, IsoCode = iso, LegacySource = source, LegacyId = key });
                    result[key] = iso;
                    break;
                default:
                    break; // not migrated: no Tenant currency has this key
            }
        }

        return result;
    }
}
