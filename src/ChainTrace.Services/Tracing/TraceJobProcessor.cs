using ChainTrace.Core.Abstractions;
using ChainTrace.Services.ChainData;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ChainTrace.Services.Tracing;

/// <summary>Claims one job and runs it. Called in a loop by the background worker, and directly by tests.</summary>
public sealed partial class TraceJobProcessor(
    ITraceRepository traces,
    TraceRunner runner,
    IUnitOfWork unitOfWork,
    TimeProvider time,
    IOptions<TracingOptions> options,
    ILogger<TraceJobProcessor> logger)
{
    /// <returns>False when there was nothing to do.</returns>
    public async Task<bool> ProcessNextAsync(CancellationToken cancellationToken)
    {
        var job = await traces.ClaimNextAsync(time.GetUtcNow(), options.Value.Lease, cancellationToken).ConfigureAwait(false);
        if (job is null)
        {
            return false;
        }

        LogStarted(job.Id, job.Attempts);
        try
        {
            await runner.RunAsync(job, cancellationToken).ConfigureAwait(false);
            LogCompleted(job.Id, job.AddressesExpanded, job.IsPartial);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            // Store a short, safe message: never raw exception text from libraries, which can contain
            // connection strings or URLs. Full details go to the server log only.
            LogFailed(error, job.Id);
            if (error is TraceSeedNotFoundException)
            {
                job.Abandon(error.Message, time.GetUtcNow());
            }
            else
            {
                job.Fail(SafeMessage(error), time.GetUtcNow());
            }

            await unitOfWork.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);
        }

        return true;
    }

    private static string SafeMessage(Exception error) => error switch
    {
        ChainDataUnavailableException => error.Message,
        InvalidDataException => "Collected data failed validation: " + error.Message,
        _ => $"Unexpected error ({error.GetType().Name}).",
    };

    [LoggerMessage(Level = LogLevel.Information, Message = "Trace {JobId} started, attempt {Attempt}")]
    private partial void LogStarted(Guid jobId, int attempt);

    [LoggerMessage(Level = LogLevel.Information, Message = "Trace {JobId} completed: {Expanded} addresses expanded, partial={Partial}")]
    private partial void LogCompleted(Guid jobId, int expanded, bool partial);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Trace {JobId} attempt failed")]
    private partial void LogFailed(Exception error, Guid jobId);
}
