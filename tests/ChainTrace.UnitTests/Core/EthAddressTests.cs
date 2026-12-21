using ChainTrace.Core.Primitives;

namespace ChainTrace.UnitTests.Core;

public class EthAddressTests
{
    private const string Checksummed = "0x00000000219ab540356cBB839Cbe05303d7705Fa";

    [Fact]
    public void Parse_normalises_to_lowercase_and_trims()
    {
        var address = EthAddress.Parse($"  {Checksummed} ");
        Assert.Equal("0x00000000219ab540356cbb839cbe05303d7705fa", address.Value);
    }

    [Fact]
    public void Differently_cased_inputs_are_the_same_address()
    {
        Assert.Equal(EthAddress.Parse(Checksummed), EthAddress.Parse(Checksummed.ToLowerInvariant()));
    }

    [Theory]
    [InlineData("")]
    [InlineData("0x123")]
    [InlineData("00000000219ab540356cBB839Cbe05303d7705Fa")]
    [InlineData("0x00000000219ab540356cBB839Cbe05303d7705Fz")]
    [InlineData("0x00000000219ab540356cBB839Cbe05303d7705Fa00")]
    [InlineData("0x00000000219ab540356cBB839Cbe05303d7705F'")]
    public void Rejects_malformed_input(string input)
    {
        Assert.False(EthAddress.TryParse(input, out _));
        Assert.Throws<FormatException>(() => EthAddress.Parse(input));
    }

    [Fact]
    public void Rejects_null() => Assert.False(EthAddress.TryParse(null, out _));
}
