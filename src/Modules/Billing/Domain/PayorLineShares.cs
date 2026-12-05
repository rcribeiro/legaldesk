namespace LegalDesk.Modules.Billing.Domain;

/// <summary>
/// A Payor's share of each line of a Matter and Item Kind, derived from the Issuance, never from the line (docs/specs/invoices.md §3.2
/// "Lines"): the Issuance holds the Payor's gross <c>g</c> for the Matter and kind; each line's share is
/// <c>Money.Round(g × value / Σ value)</c>, and the <b>remainder line</b> (the largest value, ties to the earliest by day, then id) takes
/// <c>g</c> minus the others, so the shares always add up to <c>g</c> exactly and the document, LEDES and the NFS-e agree to the cent.
/// One forward pass, no list beyond the input; cases in <c>tests/conformance/payor-line-shares.json</c>.
/// </summary>
public static class PayorLineShares
{
    /// <summary>One line of the Matter and kind: its id, its day and its value in the Pre-bill currency.</summary>
    public readonly record struct Line(Guid Id, DateOnly Day, decimal Value);

    /// <summary>
    /// The line that takes the remainder: the largest value, ties to the earliest day, then the lowest id by <see cref="Guid.CompareTo(Guid)"/>.
    /// That order agrees with PostgreSQL's <c>uuid</c> but not with Oracle's <c>RAW(16)</c> bytes: choose the line here (or store it), never
    /// with <c>ORDER BY id</c> in SQL. It depends only on the lines, so the Issuance can keep it per section for every Payor. Lines of mixed
    /// signs adding up to (nearly) zero give unbounded shares; their rule is the Domain Expert's before the first reader ships.
    /// </summary>
    public static int RemainderIndex(IReadOnlyList<Line> lines)
    {
        ArgumentOutOfRangeException.ThrowIfZero(lines.Count);
        var best = 0;
        for (var i = 1; i < lines.Count; i++)
        {
            var (a, b) = (lines[i], lines[best]);
            if (a.Value > b.Value || (a.Value == b.Value && (a.Day < b.Day || (a.Day == b.Day && a.Id.CompareTo(b.Id) < 0))))
            {
                best = i;
            }
        }

        return best;
    }

    /// <summary>
    /// Each line's share of <paramref name="gross"/>, in the lines' order. When the lines' values add up to zero (nothing to weigh by),
    /// the remainder line takes the whole gross.
    /// </summary>
    public static decimal[] Spread(decimal gross, IReadOnlyList<Line> lines)
    {
        var remainder = RemainderIndex(lines);
        var total = 0m;
        foreach (var line in lines)
        {
            total += line.Value;
        }

        var shares = new decimal[lines.Count];
        var others = 0m;
        for (var i = 0; i < lines.Count; i++)
        {
            if (i == remainder)
            {
                continue;
            }

            shares[i] = total == 0m ? 0m : Money.Round(gross * lines[i].Value / total);
            others += shares[i];
        }

        shares[remainder] = gross - others;
        return shares;
    }
}
