using ChainTrace.Core.Queries;
using ChainTrace.Services.ChainQueries;

namespace ChainTrace.UnitTests.Services;

public class TransferCursorTests
{
    [Fact]
    public void Cursor_round_trips_to_the_microsecond()
    {
        var cursor = new TransferCursor(new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero).AddTicks(1234560), 987654321);
        Assert.Equal(cursor, ChainQueryService.DecodeCursor(ChainQueryService.EncodeCursor(cursor)));
    }

    [Theory]
    [InlineData("not base64 !")]
    [InlineData("MTIz")] // "123": no id part
    [InlineData("YS5i")] // "a.b"
    public void Tampered_cursors_are_rejected(string cursor) =>
        Assert.Throws<ArgumentException>(() => ChainQueryService.DecodeCursor(cursor));

    [Fact]
    public void No_cursor_means_the_first_page() => Assert.Null(ChainQueryService.DecodeCursor(null));
}
