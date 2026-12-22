using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using ChainTrace.Services.Evidence;

namespace ChainTrace.UnitTests.Services;

public class CanonicalJsonTests
{
    /// <summary>
    /// Known answer produced by the reference Python implementation (rfc8785, Trail of Bits), the one
    /// the analytics service uses. Covers key order by UTF-16 code units (the emoji sorts before the
    /// full-width A, unlike code-point order), escaping, Hebrew, integers at the 2^53 limit.
    /// </summary>
    [Fact]
    public void Matches_the_reference_implementation_byte_for_byte()
    {
        var doc = new JsonObject
        {
            ["schema"] = "x",
            ["b"] = new JsonArray(1, -9007199254740991L, true, null),
            ["a"] = "€ \"q\" \\ \n\t\u0001 שלום 😀",
            ["é"] = "2",
            ["e"] = new JsonObject { ["z"] = 1, ["A"] = 2 },
            ["€"] = "",
            ["😀"] = 0,
            ["Ａ"] = 1,
        };

        var bytes = CanonicalJson.Serialize(doc);
        Assert.Equal(
            "{\"a\":\"€ \\\"q\\\" \\\\ \\n\\t\\u0001 שלום 😀\",\"b\":[1,-9007199254740991,true,null],\"e\":{\"A\":2,\"z\":1},\"schema\":\"x\",\"é\":\"2\",\"€\":\"\",\"😀\":0,\"Ａ\":1}",
            Encoding.UTF8.GetString(bytes));
        Assert.Equal("7ae8f7dc169924a2c235ff4fd4cb31797aa085c25ad20c0bd44a10f937f9c04e", Convert.ToHexStringLower(SHA256.HashData(bytes)));
    }

    [Fact]
    public void Insertion_order_does_not_change_the_bytes()
    {
        var one = CanonicalJson.Serialize(new JsonObject { ["a"] = 1, ["b"] = "x" });
        var two = CanonicalJson.Serialize(new JsonObject { ["b"] = "x", ["a"] = 1 });
        Assert.Equal(one, two);
    }

    [Fact]
    public void Fractions_are_refused() =>
        Assert.Throws<ArgumentException>(() => CanonicalJson.Serialize(new JsonObject { ["x"] = 1.5 }));

    [Fact]
    public void Integers_beyond_two_to_the_53_are_refused() =>
        Assert.Throws<ArgumentException>(() => CanonicalJson.Serialize(new JsonObject { ["x"] = 9007199254740992L }));

    [Fact]
    public void Unpaired_surrogates_are_refused() =>
        Assert.Throws<ArgumentException>(() => CanonicalJson.Serialize(new JsonObject { ["x"] = "\ud83d" }));

    [Theory]
    [InlineData("2026-01-01T00:00:00+00:00", "2026-01-01T00:00:00Z")]
    [InlineData("2026-01-01T02:00:00.5+02:00", "2026-01-01T00:00:00.5Z")]
    [InlineData("2026-01-01T00:00:00.1234567+00:00", "2026-01-01T00:00:00.1234567Z")]
    public void Times_are_utc_with_minimal_fraction(string input, string expected) =>
        Assert.Equal(expected, EvidenceContent.Time(DateTimeOffset.Parse(input, System.Globalization.CultureInfo.InvariantCulture)));
}
