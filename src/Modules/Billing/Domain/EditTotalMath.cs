using System.Numerics;

namespace LegalDesk.Modules.Billing.Domain;

/// <summary>
/// A time line as Edit Total sees it: its value in the rate's currency (exact, as stored), the factor that turns it into the Pre-bill's
/// currency, its rate, and whether it is protected (kept as it is; docs/specs/prebill-review.md §3.5 rule 1).
/// </summary>
public sealed record EditTotalLine(Guid LineId, decimal Value, decimal Factor, decimal Rate, bool Protected);

/// <summary>The Billable Time Edit Total gives one adjustable line, in whole minutes (a multiple of the Billing Increment).</summary>
public sealed record EditTotalShare(Guid LineId, long Minutes);

/// <summary>What Edit Total computed: <paramref name="Protected"/> = <i>P</i>, <paramref name="Adjustable"/> = <i>V</i>, the shares.</summary>
public sealed record EditTotalSpread(decimal Protected, decimal Adjustable, IReadOnlyList<EditTotalShare> Shares);

/// <summary>
/// Edit Total's spread (docs/specs/prebill-review.md §3.5 rules 2, 3 and 6; LegalDesk 12 BackOffice <c>.ia/BackOffice/11-calculos.md</c>
/// §5-§6 "UT inteira", the classic <c>Calculations.cs</c> <c>AlteraValorCaso</c>), in exact rational arithmetic:
/// <list type="bullet">
/// <item><i>P</i> = Σ value × factor of the protected lines, <i>V</i> = Σ value × factor of the others, <i>S</i> = target − <i>P</i>.</item>
/// <item><i>V</i> = 0: nothing to adjust (the caller refuses). <i>S</i> ≤ 0: every adjustable line goes to 0 minutes, never negative.</item>
/// <item>Each adjustable line <i>i</i>: share <i>q_i</i> = value_i × <i>S</i> / <i>V</i> in the rate's currency (the factor cancels
/// per line, rule 6); minutes_i = round half up (<i>q_i</i> × 60 / (rate_i × increment)) × increment: the nearest whole increment, a
/// tie going up, decided on the exact fraction (no decimal division before the comparison).</item>
/// </list>
/// The residue (what the new values reach minus the target) is left as it is: in whole-increment mode neither LegalDesk 12 version
/// closes it (the classic closes it on the largest line only with fractional time, <c>PermitirTempoFracionado</c>, which the platform
/// doesn't have: time is whole minutes in increments, ADR-0034). Values then follow from minutes through the valuation (rule 4).
/// </summary>
public static class EditTotalMath
{
    public static EditTotalSpread Distribute(IReadOnlyList<EditTotalLine> lines, decimal target, int incrementMinutes)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(incrementMinutes, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(target);
        var p = Fraction.Zero;
        var v = Fraction.Zero;
        foreach (var line in lines)
        {
            var amount = Fraction.Of(line.Value) * Fraction.Of(line.Factor);
            if (line.Protected)
            {
                p += amount;
            }
            else
            {
                v += amount;
            }
        }

        var adjustable = lines.Where(l => !l.Protected).ToList();
        if (v.IsZero)
        {
            return new(p.ToDecimal(), 0m, []);
        }

        var s = Fraction.Of(target) - p;
        var shares = new List<EditTotalShare>(adjustable.Count);
        foreach (var line in adjustable)
        {
            if (s.Sign <= 0 || line.Value <= 0m)
            {
                shares.Add(new(line.LineId, 0));
                continue;
            }

            // units = q_i × 60 / (rate_i × inc) with q_i = value_i × S / V: one exact fraction, rounded half up.
            var units = Fraction.Of(line.Value) * s * Fraction.Whole(60) / (v * Fraction.Of(line.Rate) * Fraction.Whole(incrementMinutes));
            shares.Add(new(line.LineId, (long)(units.RoundHalfUp() * incrementMinutes)));
        }

        return new(p.ToDecimal(), v.ToDecimal(), shares);
    }

    /// <summary>A non-negative-denominator exact fraction of BigIntegers: decimals convert without loss (mantissa / 10^scale).</summary>
    internal readonly record struct Fraction(BigInteger Numerator, BigInteger Denominator)
    {
        public static readonly Fraction Zero = new(BigInteger.Zero, BigInteger.One);

        public bool IsZero => Numerator.IsZero;

        public int Sign => Numerator.Sign;

        public static Fraction Whole(long value) => new(value, BigInteger.One);

        public static Fraction Of(decimal value)
        {
            var bits = decimal.GetBits(value);
            var mantissa = new BigInteger((uint)bits[0]) | (new BigInteger((uint)bits[1]) << 32) | (new BigInteger((uint)bits[2]) << 64);
            var scale = (bits[3] >> 16) & 0xFF;
            if (bits[3] < 0)
            {
                mantissa = -mantissa;
            }

            return Reduce(mantissa, BigInteger.Pow(10, scale));
        }

        public static Fraction operator +(Fraction a, Fraction b) =>
            Reduce(a.Numerator * b.Denominator + b.Numerator * a.Denominator, a.Denominator * b.Denominator);

        public static Fraction operator -(Fraction a, Fraction b) =>
            Reduce(a.Numerator * b.Denominator - b.Numerator * a.Denominator, a.Denominator * b.Denominator);

        public static Fraction operator *(Fraction a, Fraction b) => Reduce(a.Numerator * b.Numerator, a.Denominator * b.Denominator);

        public static Fraction operator /(Fraction a, Fraction b)
        {
            if (b.Numerator.IsZero)
            {
                throw new DivideByZeroException();
            }

            return Reduce(a.Numerator * b.Denominator, a.Denominator * b.Numerator);
        }

        /// <summary>The nearest integer, a half going away from zero (for the non-negative shares here: up).</summary>
        public BigInteger RoundHalfUp()
        {
            var twice = 2 * BigInteger.Abs(Numerator) + Denominator;
            var rounded = BigInteger.Divide(twice, 2 * Denominator);
            return Numerator.Sign < 0 ? -rounded : rounded;
        }

        /// <summary>For display only (sums of stored values have at most 28 significant digits).</summary>
        public decimal ToDecimal()
        {
            var whole = BigInteger.DivRem(Numerator, Denominator, out var rest);
            var result = (decimal)whole;
            if (!rest.IsZero)
            {
                // 12 decimal places are plenty for P and V, which the screen shows rounded to the cent.
                result += (decimal)BigInteger.Divide(rest * BigInteger.Pow(10, 12), Denominator) / 1_000_000_000_000m;
            }

            return result;
        }

        private static Fraction Reduce(BigInteger numerator, BigInteger denominator)
        {
            if (denominator.Sign < 0)
            {
                (numerator, denominator) = (-numerator, -denominator);
            }

            var gcd = BigInteger.GreatestCommonDivisor(numerator, denominator);
            return gcd.IsOne || gcd.IsZero ? new(numerator, denominator) : new(numerator / gcd, denominator / gcd);
        }
    }
}
