using System.Security.Cryptography;
using System.Text;
using ChainTrace.Core.Abstractions;
using ChainTrace.Core.ChainData;
using ChainTrace.Core.Ingestion;
using ChainTrace.Core.Primitives;
using ChainTrace.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ChainTrace.IntegrationTests;

/// <summary>Ingestion rules on real PostgreSQL. SYNTHETIC records, built only for these tests.</summary>
public class ChainDataStoreTests(TraceApiFactory factory) : IClassFixture<TraceApiFactory>
{
    private static readonly DateTimeOffset Time = new(2026, 2, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Token_transfer_first_creates_a_partial_transaction_that_full_details_complete_later()
    {
        var (from, to, token, tx) = (Random40(), Random40(), Random40(), TxHash.Parse(Random64()));
        var transfer = new TransferData(tx, TransferKind.Erc20, TransferPosition.Log(2), 50, Time, from, to, token, Uint256.From(5), [0]);
        await IngestAsync(Batch([transfer], []));

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ChainTrace.Data.ChainTraceDbContext>();
            var partial = await context.Transactions.SingleAsync(t => t.Hash == tx.Value);
            Assert.False(partial.HasDetails);
            Assert.Null(partial.Status);
        }

        var details = new TransactionData(tx, 50, Time, from, token, null, Uint256.Zero, Uint256.From(42), TransactionStatus.Success, [0]);
        await IngestAsync(Batch([transfer], [details]));

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ChainTrace.Data.ChainTraceDbContext>();
            var full = await context.Transactions.SingleAsync(t => t.Hash == tx.Value);
            Assert.True(full.HasDetails);
            Assert.Equal(Uint256.From(42), full.FeeWei);
            Assert.Equal(1, await context.Transfers.CountAsync(t => t.TransactionId == full.Id));
        }
    }

    [Fact]
    public async Task The_same_batch_twice_gives_the_same_transfer_ids()
    {
        var transfer = new TransferData(TxHash.Parse(Random64()), TransferKind.Internal, TransferPosition.Trace("0_1"), 60, Time, Random40(), Random40(), null, Uint256.From(9), [0]);
        var first = await IngestAsync(Batch([transfer], []));
        var second = await IngestAsync(Batch([transfer], []));
        Assert.Equal(first.TransferIds, second.TransferIds);
    }

    [Fact]
    public async Task Conflicting_data_for_one_transfer_is_refused_and_nothing_is_stored()
    {
        var tx = TxHash.Parse(Random64());
        var (from, to) = (Random40(), Random40());
        await IngestAsync(Batch([new TransferData(tx, TransferKind.Native, TransferPosition.Native, 70, Time, from, to, null, Uint256.From(1), [0])], []));

        var liar = Random40();
        var conflicting = Batch(
            [
                new TransferData(tx, TransferKind.Native, TransferPosition.Native, 70, Time, from, to, null, Uint256.From(1_000_000), [0]),
                new TransferData(TxHash.Parse(Random64()), TransferKind.Native, TransferPosition.Native, 71, Time, liar, to, null, Uint256.From(3), [0]),
            ],
            []);
        await Assert.ThrowsAsync<InvalidDataException>(() => IngestAsync(conflicting));

        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ChainTrace.Data.ChainTraceDbContext>();
        // One transaction: the second transfer of the refused batch was rolled back with it.
        Assert.False(await context.Addresses.AnyAsync(a => a.Value == liar.Value));
    }

    [Fact]
    public async Task A_snapshot_whose_hash_does_not_match_its_bytes_is_refused()
    {
        var batch = Batch([], []);
        var forged = batch with { Snapshots = [batch.Snapshots[0] with { ResponseRaw = Encoding.UTF8.GetBytes("""{"tampered":true}""") }] };
        await Assert.ThrowsAsync<InvalidDataException>(() => IngestAsync(forged));
    }

    private async Task<IngestedBatch> IngestAsync(ChainDataBatch batch)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IChainDataStore>().IngestAsync(batch, CancellationToken.None);
    }

    private static ChainDataBatch Batch(IReadOnlyList<TransferData> transfers, IReadOnlyList<TransactionData> transactions)
    {
        var raw = Encoding.UTF8.GetBytes("""{"synthetic":true}""");
        var hash = SHA256.HashData(raw);
        return new ChainDataBatch(
            [new SnapshotData("synthetic-test", "fake/store", "{}", raw, hash, hash, 200, Time, "fake/1")],
            transactions,
            transfers,
            transfers.Where(t => t.TokenContract is not null).Select(t => new AssetData(t.TokenContract!.Value, "TST", 6, [0])).ToList(),
            Truncated: false);
    }

    private static EthAddress Random40() => EthAddress.Parse("0x" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(20)));

    private static string Random64() => "0x" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
}
