using System.Text;
using ChainTrace.Core.ChainData;
using ChainTrace.Core.Chains;
using ChainTrace.Core.Evidence;
using ChainTrace.Core.Primitives;
using ChainTrace.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ChainTrace.IntegrationTests;

/// <summary>
/// Proves the database itself enforces the integrity rules, not only the C# code:
/// evidence data must stay correct even if someone writes raw SQL.
/// </summary>
public class ChainDataSchemaTests(MigratedDatabase database) : IClassFixture<MigratedDatabase>
{
    private const string UniqueViolation = PostgresErrorCodes.UniqueViolation;
    private const string CheckViolation = PostgresErrorCodes.CheckViolation;

    [Fact]
    public async Task Model_matches_the_migrations()
    {
        await using var context = database.CreateContext();
        Assert.False(context.Database.HasPendingModelChanges(), "Model changed without a migration. Run dotnet ef migrations add.");
    }

    [Fact]
    public async Task Migration_seeds_ethereum_and_its_native_asset()
    {
        await using var context = database.CreateContext();

        var ethereum = await context.Chains.SingleAsync(chain => chain.Id == KnownChains.EthereumId);
        var ether = await context.Assets.SingleAsync(asset => asset.Id == KnownChains.EtherAssetId);

        Assert.Equal("eth", ethereum.Code);
        Assert.Equal(LedgerModel.Account, ethereum.LedgerModel);
        Assert.True(ether.IsNative);
        Assert.Equal((byte)18, ether.Decimals);
        Assert.Null(ether.ContractAddressId);
    }

    [Fact]
    public async Task The_same_address_cannot_be_stored_twice_even_in_different_case()
    {
        var address = RandomAddress();
        await using (var context = database.CreateContext())
        {
            context.Addresses.Add(Address.ForEthereum(EthAddress.Parse(address)));
            await context.SaveChangesAsync();
        }

        await using var second = database.CreateContext();
        second.Addresses.Add(Address.ForEthereum(EthAddress.Parse(address.ToUpperInvariant().Replace("0X", "0x", StringComparison.Ordinal))));

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => second.SaveChangesAsync());
        Assert.Equal(UniqueViolation, SqlState(error));
    }

    [Fact]
    public async Task Database_rejects_a_malformed_ethereum_address_written_with_raw_sql()
    {
        await using var context = database.CreateContext();

        var error = await Assert.ThrowsAsync<PostgresException>(() => context.Database.ExecuteSqlRawAsync(
            "INSERT INTO addresses (chain_id, address) VALUES (1, '0xABCDEF0000000000000000000000000000000000')"));

        Assert.Equal(CheckViolation, error.SqlState);
    }

    [Fact]
    public async Task Max_uint256_amount_round_trips_exactly()
    {
        var max = Uint256.From(Uint256.MaxValue);
        long transferId;
        await using (var context = database.CreateContext())
        {
            var transfer = await AddTransferAsync(context, max, ordinal: 0);
            transferId = transfer.Id;
        }

        await using var reader = database.CreateContext();
        var stored = await reader.Transfers.SingleAsync(transfer => transfer.Id == transferId);
        Assert.Equal(max, stored.AmountRaw);
        Assert.Equal(
            "115792089237316195423570985008687907853269984665640564039457584007913129639935",
            stored.AmountRaw.ToString());
    }

    [Fact]
    public async Task Database_rejects_amounts_outside_uint256()
    {
        await using var context = database.CreateContext();
        var transfer = await AddTransferAsync(context, Uint256.From(1), ordinal: 0);

        var tooLarge = await Assert.ThrowsAsync<PostgresException>(() => context.Database.ExecuteSqlAsync(
            $"UPDATE transfers SET amount_raw = amount_raw + {Uint256.MaxValue} WHERE id = {transfer.Id}"));
        var negative = await Assert.ThrowsAsync<PostgresException>(() => context.Database.ExecuteSqlAsync(
            $"UPDATE transfers SET amount_raw = -1 WHERE id = {transfer.Id}"));

        Assert.Equal(CheckViolation, tooLarge.SqlState);
        Assert.Equal(CheckViolation, negative.SqlState);
    }

    [Fact]
    public async Task Re_ingesting_the_same_transfer_cannot_create_a_duplicate_edge()
    {
        await using var context = database.CreateContext();
        var first = await AddTransferAsync(context, Uint256.From(5), ordinal: 3);

        context.Transfers.Add(Transfer.Create(
            first.TransactionId, first.Kind, first.Position, first.FromAddressId, first.ToAddressId,
            first.AssetId, first.AmountRaw, first.BlockTime));

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        Assert.Equal(UniqueViolation, SqlState(error));
    }

    [Fact]
    public async Task Snapshot_keeps_the_exact_bytes_received()
    {
        // Whitespace and key order differ from any normalised form: they must survive storage untouched.
        var raw = Encoding.UTF8.GetBytes("{ \"status\":\"1\",  \"result\" : [] }\n");
        var snapshot = FetchSnapshot.Create(
            Guid.NewGuid(), "etherscan", "account/txlist", "{\"action\":\"txlist\"}",
            raw, Sha256Digest.Compute(raw), Sha256Digest.Compute("{}"u8), 200,
            DateTimeOffset.UtcNow, "test");

        await using (var context = database.CreateContext())
        {
            context.FetchSnapshots.Add(snapshot);
            await context.SaveChangesAsync();
        }

        await using var reader = database.CreateContext();
        var stored = await reader.FetchSnapshots.SingleAsync(s => s.Id == snapshot.Id);
        Assert.Equal(raw, stored.ResponseRaw);
        Assert.True(Sha256Digest.Matches(stored.ResponseRaw, stored.RawSha256));
    }

    [Fact]
    public async Task Database_rejects_a_digest_that_is_not_32_bytes()
    {
        await using var context = database.CreateContext();

        var error = await Assert.ThrowsAsync<PostgresException>(() => context.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO fetch_snapshots (id, source, endpoint, request_canonical, response_raw, raw_sha256,
                                         canonical_sha256, http_status, fetched_at, collector_version)
            VALUES (gen_random_uuid(), 'etherscan', 'x', 'x', '\x00', '\x0102', '\x0102', 200, now(), 'test')
            """));

        Assert.Equal(CheckViolation, error.SqlState);
    }

    private static async Task<Transfer> AddTransferAsync(ChainTrace.Data.ChainTraceDbContext context, Uint256 amount, int ordinal)
    {
        return await AddTransferAsync(context, amount, TransferPosition.Log(ordinal)).ConfigureAwait(false);
    }

    private static async Task<Transfer> AddTransferAsync(ChainTrace.Data.ChainTraceDbContext context, Uint256 amount, string position)
    {
        var from = Address.ForEthereum(EthAddress.Parse(RandomAddress()));
        var to = Address.ForEthereum(EthAddress.Parse(RandomAddress()));
        context.Addresses.AddRange(from, to);
        await context.SaveChangesAsync();

        var blockTime = new DateTimeOffset(2026, 1, 15, 12, 0, 0, TimeSpan.Zero);
        var transaction = ChainTransaction.ForEthereum(
            TxHash.Parse(RandomHex(64)), 21_000_000, blockTime, from.Id, to.Id,
            Uint256.Zero, Uint256.From(21_000), TransactionStatus.Success);
        context.Transactions.Add(transaction);
        await context.SaveChangesAsync();

        var transfer = Transfer.Create(
            transaction.Id, TransferKind.Erc20, position, from.Id, to.Id, KnownChains.EtherAssetId, amount, blockTime);
        context.Transfers.Add(transfer);
        await context.SaveChangesAsync();
        return transfer;
    }

    private static string RandomAddress() => RandomHex(40);

    private static string RandomHex(int length) =>
        "0x" + Convert.ToHexStringLower(System.Security.Cryptography.RandomNumberGenerator.GetBytes(length / 2));

    private static string? SqlState(DbUpdateException error) => (error.InnerException as PostgresException)?.SqlState;
}
