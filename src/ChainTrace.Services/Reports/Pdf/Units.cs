using System.Globalization;
using System.Numerics;

namespace ChainTrace.Services.Reports.Pdf;

/// <summary>Amounts are integers in the smallest unit (wei); this shows them in whole units, exactly.</summary>
internal static class Units
{
    public static string Format(string raw, int? decimals, int maxFractionDigits = 8)
    {
        if (!BigInteger.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var value))
        {
            return raw;
        }

        if (decimals is null or 0)
        {
            return value.ToString("N0", CultureInfo.InvariantCulture);
        }

        var scale = BigInteger.Pow(10, decimals.Value);
        var whole = BigInteger.DivRem(value, scale, out var remainder);
        var fraction = remainder.ToString(CultureInfo.InvariantCulture).PadLeft(decimals.Value, '0');
        fraction = fraction[..Math.Min(maxFractionDigits, fraction.Length)].TrimEnd('0');
        var text = whole.ToString("N0", CultureInfo.InvariantCulture);
        if (fraction.Length > 0)
        {
            return $"{text}.{fraction}";
        }

        return whole.IsZero && !value.IsZero ? $"<0.{new string('0', maxFractionDigits - 1)}1" : text;
    }

    public static string Asset(EdgeModel edge) =>
        edge.Kind == "Erc20" ? edge.Symbol ?? "?" : "ETH";

    public static int? Decimals(EdgeModel edge) => edge.Kind == "Erc20" ? edge.Decimals : 18;
}
