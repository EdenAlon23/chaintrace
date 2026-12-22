namespace ChainTrace.Services.Tracing;

public sealed class TracingOptions
{
    public const string SectionName = "Tracing";

    public bool WorkerEnabled { get; set; } = true;
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>How long a claimed job stays reserved without progress before another worker may take it over.</summary>
    public TimeSpan Lease { get; set; } = TimeSpan.FromMinutes(15);
}
