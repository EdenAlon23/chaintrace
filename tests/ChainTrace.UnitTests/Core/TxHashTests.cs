using ChainTrace.Core.Primitives;

namespace ChainTrace.UnitTests.Core;

public class TxHashTests
{
    [Fact]
    public void Parse_normalises_to_lowercase()
    {
        var hash = TxHash.Parse("0x" + new string('A', 64));
        Assert.Equal("0x" + new string('a', 64), hash.Value);
    }

    [Theory]
    [InlineData("0x")]
    [InlineData("0x00000000219ab540356cBB839Cbe05303d7705Fa")]
    public void Rejects_wrong_length(string input) => Assert.False(TxHash.TryParse(input, out _));
}
