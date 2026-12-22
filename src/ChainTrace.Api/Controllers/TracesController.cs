using ChainTrace.Api.Auth;
using ChainTrace.Api.Contracts;
using ChainTrace.Services.Tracing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ChainTrace.Api.Controllers;

/// <summary>
/// Traces run in the background: POST answers 202 Accepted at once with the job's URL, and the
/// client polls it. A trace takes tens of seconds under the 3 calls/s limit, too long for one request.
/// </summary>
[ApiController]
[Route("api/v1/traces")]
[Authorize(Policy = AuthConstants.InvestigatorPolicy)]
public sealed class TracesController(TraceService traces) : ControllerBase
{
    [HttpPost]
    [EnableRateLimiting(AuthConstants.TraceRateLimitPolicy)]
    public async Task<ActionResult<TraceJobDto>> Create(CreateTraceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.FromBlock > request.ToBlock)
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "fromBlock must not be after toBlock.");
        }

        try
        {
            TraceService.ParseSeed(request.Seed);
        }
        catch (ArgumentException)
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Seed must be an Ethereum address or a transaction hash.");
        }

        var job = await traces.CreateAsync(
            User.ToCaller(),
            new TraceRequest(request.Seed, request.MaxDepth, request.FanoutCap, request.FromBlock, request.ToBlock),
            cancellationToken);
        return AcceptedAtAction(nameof(Get), new { id = job.Id }, TraceJobDto.From(job));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<TraceJobDto>> Get(Guid id, CancellationToken cancellationToken)
    {
        var job = await traces.FindVisibleAsync(User.ToCaller(), id, cancellationToken);
        return job is null ? NotFound() : TraceJobDto.From(job);
    }

    /// <summary>The graph so far. While the job runs this is a partial view; Status says which.</summary>
    [HttpGet("{id:guid}/graph")]
    public async Task<ActionResult<TraceGraphDto>> Graph(Guid id, CancellationToken cancellationToken)
    {
        var caller = User.ToCaller();
        var job = await traces.FindVisibleAsync(caller, id, cancellationToken);
        if (job is null)
        {
            return NotFound();
        }

        var graph = await traces.GetGraphAsync(caller, id, cancellationToken);
        return TraceGraphDto.From(job, graph!);
    }
}
