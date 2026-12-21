namespace ChainTrace.Services.Auth;

public sealed class AuthOptions
{
    public const string SectionName = "Auth";

    public int MaxFailedLogins { get; set; } = 5;
    public TimeSpan LockoutDuration { get; set; } = TimeSpan.FromMinutes(15);
    public TimeSpan RefreshTokenLifetime { get; set; } = TimeSpan.FromDays(7);
}
