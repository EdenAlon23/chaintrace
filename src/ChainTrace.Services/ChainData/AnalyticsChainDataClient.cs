using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ChainTrace.Core.Abstractions;
using ChainTrace.Core.ChainData;
using ChainTrace.Core.Chains;
using ChainTrace.Core.Ingestion;
using ChainTrace.Core.Primitives;
using Microsoft.Extensions.Options;

namespace ChainTrace.Services.ChainData;

/// <summary>Thrown when the analytics service fails; the message is safe to store and show.</summary>
public sealed class ChainDataUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Calls the internal analytics service and turns its JSON into validated Core records.
/// Anything malformed is rejected here, at the trust boundary, rather than deep inside ingestion.
/// </summary>
public sealed class AnalyticsChainDataClient(HttpClient http, IOptions<AnalyticsOptions> options) : IChainDataClient
{
    public const int MaxRecordsPerSource = 1000;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<ChainDataBatch> GetAddressActivityAsync(
        EthAddress address,
        long? fromBlock,
        long? toBlock,
        IReadOnlyCollection<EthAddress> knownTokenContracts,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(knownTokenContracts);
        var body = new AddressActivityRequestDto(
            address.Value, fromBlock, toBlock, MaxRecordsPerSource, knownTokenContracts.Select(c => c.Value).Order(StringComparer.Ordinal).ToList());
        var response = await PostAsync("internal/v1/eth/address-activity", body, cancellationToken).ConfigureAwait(false);
        return response is null
            ? throw new ChainDataUnavailableException("Analytics returned 404 for an address query.")
            : Map(response);
    }

    public async Task<ChainDataBatch?> GetTransactionAsync(TxHash hash, CancellationToken cancellationToken)
    {
        var response = await PostAsync("internal/v1/eth/transaction", new TransactionRequestDto(hash.Value), cancellationToken).ConfigureAwait(false);
        return response is null ? null : Map(response);
    }

    private async Task<ChainDataResponseDto?> PostAsync<TBody>(string path, TBody body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body, options: Json) };
        request.Headers.Add("X-Internal-Token", options.Value.InternalToken);
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException error)
        {
            throw new ChainDataUnavailableException("Analytics service is unreachable.", error);
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new ChainDataUnavailableException(
                    $"Analytics service answered {(int)response.StatusCode}: {await ReadDetailAsync(response, cancellationToken).ConfigureAwait(false)}");
            }

            return await response.Content.ReadFromJsonAsync<ChainDataResponseDto>(Json, cancellationToken).ConfigureAwait(false)
                ?? throw new ChainDataUnavailableException("Analytics service returned an empty body.");
        }
    }

    private static async Task<string> ReadDetailAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            using var document = await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false), cancellationToken: cancellationToken).ConfigureAwait(false);
            var detail = document.RootElement.TryGetProperty("detail", out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
            return detail is null ? "no detail" : detail[..Math.Min(detail.Length, 200)];
        }
        catch (JsonException)
        {
            return "no detail";
        }
    }

    internal static ChainDataBatch Map(ChainDataResponseDto dto)
    {
        if (dto.ChainId != KnownChains.EthereumId)
        {
            throw new InvalidDataException($"Unexpected chain id {dto.ChainId}.");
        }

        var snapshots = dto.Snapshots.Select(s => new SnapshotData(
            s.Source, s.Endpoint, s.RequestCanonical, Convert.FromBase64String(s.ResponseRawB64),
            Convert.FromHexString(s.RawSha256), Convert.FromHexString(s.CanonicalSha256), s.HttpStatus, s.FetchedAt, s.CollectorVersion)).ToList();

        var transactions = dto.Transactions.Select(t => new TransactionData(
            TxHash.Parse(t.Hash), t.BlockNumber, t.BlockTime, EthAddress.Parse(t.FromAddress), OptionalAddress(t.ToAddress),
            OptionalAddress(t.CreatedContract), Uint256.Parse(t.ValueWei), Uint256.Parse(t.FeeWei),
            Enum.Parse<TransactionStatus>(t.Status, ignoreCase: false), t.Evidence)).ToList();

        var transfers = dto.Transfers.Select(t =>
        {
            var kind = Enum.Parse<TransferKind>(t.Kind, ignoreCase: false);
            var position = kind switch
            {
                TransferKind.Native => TransferPosition.Native,
                TransferKind.Erc20 => TransferPosition.Log(t.LogIndex ?? throw new InvalidDataException("ERC-20 transfer without a log index.")),
                TransferKind.Internal => TransferPosition.Trace(t.TraceId ?? throw new InvalidDataException("Internal transfer without a trace id.")),
                _ => throw new InvalidDataException($"Unknown transfer kind {t.Kind}."),
            };
            return new TransferData(
                TxHash.Parse(t.TxHash), kind, position, t.BlockNumber, t.BlockTime, EthAddress.Parse(t.FromAddress),
                EthAddress.Parse(t.ToAddress), OptionalAddress(t.TokenContract), Uint256.Parse(t.AmountRaw), t.Evidence);
        }).ToList();

        var assets = dto.Assets.Select(a => new AssetData(
            EthAddress.Parse(a.Contract), a.Symbol, a.Decimals is >= 0 and <= Asset.MaxDecimals ? (byte)a.Decimals.Value : null, a.Evidence)).ToList();

        var batch = new ChainDataBatch(snapshots, transactions, transfers, assets, dto.Truncated);
        batch.Validate();
        return batch;
    }

    private static EthAddress? OptionalAddress(string? value) => value is null ? null : EthAddress.Parse(value);
}
