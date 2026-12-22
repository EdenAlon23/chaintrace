using ChainTrace.Core.ChainData;
using ChainTrace.Core.Ingestion;
using ChainTrace.Core.Primitives;
using ChainTrace.Services.Tracing;

namespace ChainTrace.UnitTests.Services;

public class TraceRunnerTests
{
    private const string Seed = "0x00000000000000000000000000000000000000aa";
    private static readonly DateTimeOffset Time = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static string Address(int n) => "0x" + n.ToString("x40", System.Globalization.CultureInfo.InvariantCulture);

    private static TransferData Edge(string from, string to, int minutes) => new(
        TxHash.Parse("0x" + (minutes + 1).ToString("x64", System.Globalization.CultureInfo.InvariantCulture)), TransferKind.Native,
        TransferPosition.Native, 1, Time.AddMinutes(minutes), EthAddress.Parse(from), EthAddress.Parse(to), null, Uint256.From(1), [0]);

    [Fact]
    public void Counterparties_are_ranked_by_count_then_recency_then_address()
    {
        var transfers = new List<TransferData>
        {
            Edge(Seed, Address(3), 1),
            Edge(Address(2), Seed, 2),
            Edge(Seed, Address(2), 3), // 2 has two transfers: first
            Edge(Seed, Address(4), 9), // 4 is more recent than 3: second
            Edge(Seed, Address(5), 1), // 5 ties with 3 on count and time: address order
        };

        var (chosen, dropped) = TraceRunner.SelectCounterparties(Seed, transfers, fanoutCap: 3);
        Assert.Equal([Address(2), Address(4), Address(3)], chosen);
        Assert.True(dropped);
    }

    [Fact]
    public void Self_transfers_are_not_counterparties_and_nothing_is_dropped_under_the_cap()
    {
        var (chosen, dropped) = TraceRunner.SelectCounterparties(Seed, [Edge(Seed, Seed, 1), Edge(Seed, Address(1), 2)], 25);
        Assert.Equal([Address(1)], chosen);
        Assert.False(dropped);
    }

    [Theory]
    [InlineData("0x00000000000000000000000000000000000000AA", "Address")]
    [InlineData(" 0x" + "11111111111111111111111111111111111111111111111111111111111111ff ", "Transaction")]
    public void Seed_is_recognised_and_normalised(string input, string expectedType)
    {
        var (type, value) = TraceService.ParseSeed(input);
        Assert.Equal(expectedType, type.ToString());
        Assert.Equal(input.Trim().ToLowerInvariant(), value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0x123")]
    [InlineData("vitalik.eth")]
    public void Anything_else_is_not_a_seed(string? input) => Assert.Throws<ArgumentException>(() => TraceService.ParseSeed(input));
}
