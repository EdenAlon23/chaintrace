using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ChainTrace.Core.Abstractions;
using ChainTrace.Core.ChainData;
using ChainTrace.Core.Ingestion;
using ChainTrace.Core.Primitives;
using Microsoft.Extensions.DependencyInjection;

namespace ChainTrace.IntegrationTests.Infrastructure;

/// <summary>
/// An in-memory chain for testing OUR pipeline (expansion, fan-out, idempotency, failure handling).
///
/// SYNTHETIC TEST DATA: addresses, amounts and snapshot bodies are invented and labelled as such in
/// every snapshot ("synthetic": true). It is registered only in tests; the product talks to the
/// analytics service, whose behaviour against real Etherscan responses is tested with recordings.
/// </summary>
public sealed class FakeChainDataClient : IChainDataClient
{
    public sealed record Edge(string From, string To, TransferKind Kind, long Amount, string? Token = null);

    public List<Edge> Edges { get; } = [];
    public HashSet<string> MissingTransactions { get; } = new(StringComparer.Ordinal);
    public Func<string, Exception?> FailFor { get; set; } = _ => null;
    public int AddressCalls { get; private set; }

    public static string Address(int n) => "0x" + n.ToString("x40", CultureInfo.InvariantCulture);

    public static string TxOf(int edgeIndex) => "0x" + (edgeIndex + 1).ToString("x64", CultureInfo.InvariantCulture);

    public Task<ChainDataBatch> GetAddressActivityAsync(
        EthAddress address, long? fromBlock, long? toBlock, IReadOnlyCollection<EthAddress> knownTokenContracts, CancellationToken cancellationToken)
    {
        AddressCalls++;
        if (FailFor(address.Value) is { } error)
        {
            throw error;
        }

        var touching = Edges.Select((edge, index) => (edge, index))
            .Where(x => x.edge.From == address.Value || x.edge.To == address.Value)
            .ToList();
        return Task.FromResult(Batch($"address:{address.Value}", touching));
    }

    public Task<ChainDataBatch?> GetTransactionAsync(TxHash hash, CancellationToken cancellationToken)
    {
        if (MissingTransactions.Contains(hash.Value))
        {
            return Task.FromResult<ChainDataBatch?>(null);
        }

        var match = Edges.Select((edge, index) => (edge, index)).Where(x => TxOf(x.index) == hash.Value).ToList();
        return Task.FromResult<ChainDataBatch?>(match.Count == 0 ? null : Batch($"tx:{hash.Value}", match));
    }

    private static ChainDataBatch Batch(string subject, List<(Edge Edge, int Index)> edges)
    {
        var raw = JsonSerializer.SerializeToUtf8Bytes(new { synthetic = true, subject, edges = edges.Select(e => e.Index) });
        var hash = SHA256.HashData(raw);
        var snapshot = new SnapshotData(
            "synthetic-test", "fake/" + subject.Split(':')[0], subject, raw, hash, hash, 200,
            new DateTimeOffset(2026, 12, 22, 0, 0, 0, TimeSpan.Zero), "fake-chain/1");

        var transfers = new List<TransferData>();
        var transactions = new List<TransactionData>();
        var assets = new List<AssetData>();
        foreach (var (edge, index) in edges)
        {
            var tx = TxHash.Parse(TxOf(index));
            var time = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).AddMinutes(index);
            var token = edge.Token is null ? (EthAddress?)null : EthAddress.Parse(edge.Token);
            transfers.Add(new TransferData(
                tx, edge.Kind, edge.Kind == TransferKind.Erc20 ? TransferPosition.Log(0) : TransferPosition.Native,
                1000 + index, time, EthAddress.Parse(edge.From), EthAddress.Parse(edge.To), token, Uint256.From(edge.Amount), [0]));
            if (edge.Kind == TransferKind.Native)
            {
                transactions.Add(new TransactionData(
                    tx, 1000 + index, time, EthAddress.Parse(edge.From), EthAddress.Parse(edge.To), null,
                    Uint256.From(edge.Amount), Uint256.From(21_000), TransactionStatus.Success, [0]));
            }

            if (token is { } contract)
            {
                assets.Add(new AssetData(contract, "TST", 6, [0]));
            }
        }

        return new ChainDataBatch([snapshot], transactions, transfers, assets, Truncated: false);
    }
}

public sealed class TraceApiFactory : ApiFactory
{
    public FakeChainDataClient Chain { get; } = new();

    protected override void ConfigureTestServices(IServiceCollection services)
    {
        var existing = services.Where(d => d.ServiceType == typeof(IChainDataClient)).ToList();
        foreach (var descriptor in existing)
        {
            services.Remove(descriptor);
        }

        services.AddSingleton<IChainDataClient>(Chain);
    }
}
