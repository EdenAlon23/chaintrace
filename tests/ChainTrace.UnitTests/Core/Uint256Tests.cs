using System.Numerics;
using ChainTrace.Core.Primitives;

namespace ChainTrace.UnitTests.Core;

public class Uint256Tests
{
    [Fact]
    public void Max_value_has_78_digits()
    {
        Assert.Equal(78, Uint256.MaxValue.ToString(System.Globalization.CultureInfo.InvariantCulture).Length);
    }

    [Fact]
    public void Accepts_the_full_range()
    {
        Assert.Equal(BigInteger.Zero, Uint256.From(BigInteger.Zero).Value);
        Assert.Equal(Uint256.MaxValue, Uint256.From(Uint256.MaxValue).Value);
    }

    [Fact]
    public void Rejects_negative_and_overflow()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Uint256.From(BigInteger.MinusOne));
        Assert.Throws<ArgumentOutOfRangeException>(() => Uint256.From(Uint256.MaxValue + 1));
    }

    [Fact]
    public void Parses_a_value_larger_than_decimal_and_double_can_hold_exactly()
    {
        // 1e30 wei: decimal overflows at about 7.9e28, double would round it.
        const string digits = "1000000000000000000000000000001";
        Assert.Equal(digits, Uint256.Parse(digits).ToString());
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("1.5")]
    [InlineData("1e18")]
    [InlineData("1,000")]
    [InlineData(" 1")]
    [InlineData("0x10")]
    public void Parse_accepts_plain_decimal_digits_only(string input) =>
        Assert.Throws<FormatException>(() => Uint256.Parse(input));

    [Fact]
    public void Compares_by_value()
    {
        Assert.True(Uint256.From(2) > Uint256.From(1));
        Assert.Equal(Uint256.Parse("42"), Uint256.From(42));
    }
}
