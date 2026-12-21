using System.Text;
using ChainTrace.Core.Evidence;
using ChainTrace.Core.Primitives;

namespace ChainTrace.UnitTests.Core;

public class FetchSnapshotTests
{
    private static readonly byte[] Raw = Encoding.UTF8.GetBytes("{\"status\":\"1\"}");

    [Fact]
    public void Accepts_a_snapshot_whose_hash_matches_its_bytes()
    {
        var snapshot = Create(Sha256Digest.Compute(Raw));
        Assert.Equal(Sha256Digest.Compute(Raw), snapshot.RawSha256);
    }

    [Fact]
    public void Refuses_a_snapshot_whose_hash_does_not_match_its_bytes()
    {
        var wrong = Sha256Digest.Compute(Encoding.UTF8.GetBytes("{\"status\":\"0\"}"));
        Assert.Throws<ArgumentException>(() => Create(wrong));
    }

    [Fact]
    public void Copies_input_arrays_so_later_mutation_cannot_alter_evidence()
    {
        var raw = Raw.ToArray();
        var snapshot = FetchSnapshot.Create(
            Guid.NewGuid(), "etherscan", "account/txlist", "{}", raw, Sha256Digest.Compute(raw),
            Sha256Digest.Compute(raw), 200, DateTimeOffset.UtcNow, "test");

        raw[0] = (byte)'X';

        Assert.True(Sha256Digest.Matches(snapshot.ResponseRaw, snapshot.RawSha256));
    }

    [Fact]
    public void Stores_fetch_time_in_utc()
    {
        var local = new DateTimeOffset(2026, 12, 21, 18, 0, 0, TimeSpan.FromHours(2));
        var snapshot = FetchSnapshot.Create(
            Guid.NewGuid(), "etherscan", "account/txlist", "{}", Raw, Sha256Digest.Compute(Raw),
            Sha256Digest.Compute(Raw), 200, local, "test");

        Assert.Equal(TimeSpan.Zero, snapshot.FetchedAt.Offset);
        Assert.Equal(local.UtcDateTime, snapshot.FetchedAt.UtcDateTime);
    }

    private static FetchSnapshot Create(byte[] rawSha256) =>
        FetchSnapshot.Create(
            Guid.NewGuid(), "etherscan", "account/txlist", "{}", Raw, rawSha256,
            Sha256Digest.Compute(Raw), 200, DateTimeOffset.UtcNow, "test");
}
