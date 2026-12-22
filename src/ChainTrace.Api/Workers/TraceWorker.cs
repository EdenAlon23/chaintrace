using ChainTrace.Services.Tracing;
using Microsoft.Extensions.Options;

namespace ChainTrace.Api.Workers;

/// <summary>
/// Runs queued traces inside the API process (phase 1). Several API instances can run this at once:
/// the SKIP LOCKED claim guarantees each job goes to exactly one of them.
/// </summary>
internal sealed partial class TraceWorker(IServiceScopeFactory scopes, IOptions<TracingOptions> options, ILogger<TraceWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var worked = false;
            try
            {
                // A fresh scope (DbContext) per job: a failed job cannot leave stale state for the next one.
                await using var scope = scopes.CreateAsyncScope();
                worked = await scope.ServiceProvider.GetRequiredService<TraceJobProcessor>().ProcessNextAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception error)
            {
                // E.g. the database is briefly unreachable. Keep the worker alive and try again later.
                LogLoopError(error);
            }

            if (!worked)
            {
                try
                {
                    await Task.Delay(options.Value.PollInterval, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Trace worker loop failed")]
    private partial void LogLoopError(Exception error);
}
