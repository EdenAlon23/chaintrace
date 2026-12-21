using System.Globalization;
using System.Numerics;

namespace ChainTrace.Core.Primitives;

/// <summary>
/// An unsigned 256-bit integer, the native word size of the EVM. Token and wei amounts are uint256.
/// decimal (96-bit), double (53-bit mantissa) and JavaScript numbers cannot hold it exactly,
/// so amounts travel as BigInteger in C#, numeric(78,0) in Postgres and decimal strings in JSON.
/// </summary>
public readonly record struct Uint256 : IComparable<Uint256>
{
    /// <summary>2^256 - 1, which has 78 decimal digits: hence numeric(78,0).</summary>
    public static readonly BigInteger MaxValue = (BigInteger.One << 256) - 1;

    public static readonly Uint256 Zero = new(BigInteger.Zero);

    private Uint256(BigInteger value) => Value = value;

    public BigInteger Value { get; }

    public static Uint256 From(BigInteger value) =>
        value.Sign < 0 || value > MaxValue
            ? throw new ArgumentOutOfRangeException(nameof(value), "Value must be between 0 and 2^256 - 1.")
            : new Uint256(value);

    /// <summary>Parses a base-10 string with digits only: no sign, separators, decimals or exponent.</summary>
    public static Uint256 Parse(string decimalDigits)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(decimalDigits);
        if (!decimalDigits.All(char.IsAsciiDigit))
        {
            throw new FormatException("Amount must contain decimal digits only.");
        }

        return From(BigInteger.Parse(decimalDigits, NumberStyles.None, CultureInfo.InvariantCulture));
    }

    public int CompareTo(Uint256 other) => Value.CompareTo(other.Value);

    public static bool operator <(Uint256 left, Uint256 right) => left.CompareTo(right) < 0;
    public static bool operator >(Uint256 left, Uint256 right) => left.CompareTo(right) > 0;
    public static bool operator <=(Uint256 left, Uint256 right) => left.CompareTo(right) <= 0;
    public static bool operator >=(Uint256 left, Uint256 right) => left.CompareTo(right) >= 0;

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
