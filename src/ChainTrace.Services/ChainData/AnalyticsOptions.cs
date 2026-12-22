using System.ComponentModel.DataAnnotations;

namespace ChainTrace.Services.ChainData;

public sealed class AnalyticsOptions
{
    public const string SectionName = "Analytics";

    [Required]
    public Uri? BaseUrl { get; set; }

    /// <summary>Shared secret for X-Internal-Token. From the environment only, never from appsettings in the repo.</summary>
    [Required]
    [MinLength(16)]
    public string InternalToken { get; set; } = string.Empty;

    /// <summary>A two-hop address with a long history takes minutes at 3 Etherscan calls per second.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(10);
}
