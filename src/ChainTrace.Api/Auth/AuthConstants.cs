namespace ChainTrace.Api.Auth;

public static class AuthConstants
{
    public const string AdminPolicy = "AdminOnly";
    public const string InvestigatorPolicy = "Investigator";
    public const string AuthRateLimitPolicy = "auth";
    public const string TraceRateLimitPolicy = "traces";
    public const string ReportRateLimitPolicy = "reports";

    /// <summary>__Secure- prefix: browsers only accept the cookie over HTTPS with the Secure flag.</summary>
    public const string RefreshCookieName = "__Secure-ct_refresh";

    /// <summary>The cookie is only ever sent to the auth endpoints, never to the rest of the API.</summary>
    public const string RefreshCookiePath = "/api/v1/auth";

    /// <summary>
    /// Required on cookie-authenticated endpoints. A cross-site form cannot set custom headers, and a
    /// cross-origin script needs a CORS preflight that the strict CORS policy refuses: so no CSRF.
    /// </summary>
    public const string CsrfHeaderName = "X-Requested-With";
    public const string CsrfHeaderValue = "ChainTrace";
}
