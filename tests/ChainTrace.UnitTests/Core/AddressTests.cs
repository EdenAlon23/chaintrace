using ChainTrace.Core.ChainData;
using ChainTrace.Core.Primitives;

namespace ChainTrace.UnitTests.Core;

public class AddressTests
{
    [Fact]
    public void Activity_window_only_widens()
    {
        var address = Address.ForEthereum(EthAddress.Parse("0x" + new string('1', 40)));
        var jan = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var mar = jan.AddMonths(2);
        var feb = jan.AddMonths(1);

        address.RecordActivity(feb);
        address.RecordActivity(jan);
        address.RecordActivity(mar);
        address.RecordActivity(feb);

        Assert.Equal(jan, address.FirstSeenAt);
        Assert.Equal(mar, address.LastSeenAt);
    }
}
