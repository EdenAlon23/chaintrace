using ChainTrace.Api.Auth;
using ChainTrace.Api.Contracts;
using ChainTrace.Services.ChainQueries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ChainTrace.Api.Controllers;

/// <summary>Address and transaction views over data already collected. They never call Etherscan: a trace does that.</summary>
[ApiController]
[Authorize(Policy = AuthConstants.InvestigatorPolicy)]
public sealed class LookupController(ChainQueryService chain) : ControllerBase
{
    /// <summary>One search box: an address or a transaction hash. 404 means nothing is stored yet; start a trace.</summary>
    [HttpGet("api/v1/lookup/{query}")]
    public async Task<ActionResult<LookupDto>> Lookup(string query, CancellationToken cancellationToken)
    {
        var result = await chain.LookupAsync(query, cancellationToken);
        return result switch
        {
            { Address: { } address } => new LookupDto("address", AddressDto.From(address), null),
            { Transaction: { } tx } => new LookupDto("transaction", null, TransactionDto.FromDetail(tx)),
            _ => NotFound(),
        };
    }

    [HttpGet("api/v1/addresses/{address}")]
    public async Task<ActionResult<AddressDto>> Address(string address, CancellationToken cancellationToken)
    {
        var summary = await chain.FindAddressAsync(address, cancellationToken);
        return summary is null ? NotFound() : AddressDto.From(summary);
    }

    /// <summary>Newest first. Asset is "native" or a token contract; from/to bound the block time (to is exclusive).</summary>
    [HttpGet("api/v1/addresses/{address}/transfers")]
    public async Task<ActionResult<PageDto<GraphEdgeDto>>> Transfers(
        string address,
        [FromQuery] Core.Queries.TransferDirection direction = Core.Queries.TransferDirection.Both,
        [FromQuery] string? asset = null,
        [FromQuery] DateTimeOffset? from = null,
        [FromQuery] DateTimeOffset? to = null,
        [FromQuery] string? cursor = null,
        [FromQuery, System.ComponentModel.DataAnnotations.Range(1, 100)] int limit = 50,
        CancellationToken cancellationToken = default)
    {
        if (from > to)
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "from must not be after to.");
        }

        var page = await chain.GetTransfersAsync(address, direction, asset, from, to, cursor, limit, cancellationToken);
        return page is null ? NotFound() : new PageDto<GraphEdgeDto>(page.Items.Select(GraphEdgeDto.FromEdge).ToList(), page.NextCursor);
    }

    /// <summary>Everything stored within 1 or 2 hops, in both directions, capped at 500 nodes and 2000 edges.</summary>
    [HttpGet("api/v1/addresses/{address}/neighborhood")]
    public async Task<ActionResult<NeighborhoodDto>> Neighborhood(
        string address,
        [FromQuery, System.ComponentModel.DataAnnotations.Range(1, Core.Tracing.TraceJob.MaxDepthLimit)] int depth = 1,
        [FromQuery] DateTimeOffset? from = null,
        [FromQuery] DateTimeOffset? to = null,
        CancellationToken cancellationToken = default)
    {
        if (from > to)
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "from must not be after to.");
        }

        var graph = await chain.GetNeighborhoodAsync(address, depth, from, to, cancellationToken);
        return graph is null ? NotFound() : NeighborhoodDto.From(address.Trim().ToLowerInvariant(), depth, graph);
    }

    [HttpGet("api/v1/transactions/{hash}")]
    public async Task<ActionResult<TransactionDto>> Transaction(string hash, CancellationToken cancellationToken)
    {
        var tx = await chain.FindTransactionAsync(hash, cancellationToken);
        return tx is null ? NotFound() : TransactionDto.FromDetail(tx);
    }
}
