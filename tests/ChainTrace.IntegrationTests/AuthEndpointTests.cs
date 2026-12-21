using System.Net;
using System.Net.Http.Json;
using ChainTrace.IntegrationTests.Infrastructure;
using static ChainTrace.IntegrationTests.Infrastructure.AuthClient;

namespace ChainTrace.IntegrationTests;

public class AuthEndpointTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Login_returns_access_token_and_a_locked_down_refresh_cookie()
    {
        using var client = factory.CreateHttpsClient();
        using var response = await LoginAsync(client, ApiFactory.AdminEmail, ApiFactory.AdminPassword);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<TokenResponse>(Json);
        Assert.False(string.IsNullOrEmpty(body!.AccessToken));
        Assert.Equal("Admin", body.User.Role);

        var cookie = RefreshSetCookie(response)!.ToLowerInvariant();
        Assert.Contains("httponly", cookie, StringComparison.Ordinal);
        Assert.Contains("secure", cookie, StringComparison.Ordinal);
        Assert.Contains("samesite=strict", cookie, StringComparison.Ordinal);
        Assert.Contains("path=/api/v1/auth", cookie, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Email_is_case_insensitive()
    {
        using var client = factory.CreateHttpsClient();
        using var response = await LoginAsync(client, "  ADMIN@ChainTrace.test ", ApiFactory.AdminPassword);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_user_and_wrong_password_are_indistinguishable()
    {
        using var client = factory.CreateHttpsClient();
        var (admin, _) = await LoginOkAsync(client, ApiFactory.AdminEmail, ApiFactory.AdminPassword);
        await CreateUserAsync(client, admin.AccessToken, "probe@chaintrace.test", "Investigator");

        using var unknown = await LoginAsync(client, "nobody@chaintrace.test", "whatever-password");
        using var wrong = await LoginAsync(client, "probe@chaintrace.test", "wrong-password-123");

        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.Equal(await TitleOf(unknown), await TitleOf(wrong));
    }

    [Fact]
    public async Task Account_locks_after_five_failures_even_with_the_right_password()
    {
        using var client = factory.CreateHttpsClient();
        var (admin, _) = await LoginOkAsync(client, ApiFactory.AdminEmail, ApiFactory.AdminPassword);
        const string email = "lockme@chaintrace.test";
        const string password = "a-long-enough-password";
        await CreateUserAsync(client, admin.AccessToken, email, "Investigator", password);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var failed = await LoginAsync(client, email, "not-the-password");
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }

        using var locked = await LoginAsync(client, email, password);
        Assert.Equal(HttpStatusCode.Unauthorized, locked.StatusCode);
    }

    [Fact]
    public async Task Refresh_rotates_the_token_and_a_replayed_token_revokes_the_whole_family()
    {
        using var client = factory.CreateHttpsClient();
        var (_, first) = await LoginOkAsync(client, ApiFactory.AdminEmail, ApiFactory.AdminPassword);

        using var rotated = await RefreshAsync(client, first);
        Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
        var second = RefreshCookieValue(rotated)!;
        Assert.NotEqual(first, second);

        // An attacker replays the stolen first token.
        using var replay = await RefreshAsync(client, first);
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);

        // The legitimate holder's current token dies with the family: both must sign in again.
        using var afterReuse = await RefreshAsync(client, second);
        Assert.Equal(HttpStatusCode.Unauthorized, afterReuse.StatusCode);
    }

    [Fact]
    public async Task Refresh_without_the_anti_forgery_header_is_rejected()
    {
        using var client = factory.CreateHttpsClient();
        var (_, cookie) = await LoginOkAsync(client, ApiFactory.AdminEmail, ApiFactory.AdminPassword);

        using var response = await RefreshAsync(client, cookie, withCsrfHeader: false);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Garbage_refresh_token_is_rejected()
    {
        using var client = factory.CreateHttpsClient();
        using var response = await RefreshAsync(client, "not-a-token");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Logout_revokes_the_refresh_token()
    {
        using var client = factory.CreateHttpsClient();
        var (_, cookie) = await LoginOkAsync(client, ApiFactory.AdminEmail, ApiFactory.AdminPassword);

        using var logout = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/logout");
        logout.Headers.Add("Cookie", $"__Secure-ct_refresh={cookie}");
        logout.Headers.Add("X-Requested-With", "ChainTrace");
        using var logoutResponse = await client.SendAsync(logout);
        Assert.Equal(HttpStatusCode.NoContent, logoutResponse.StatusCode);

        using var refresh = await RefreshAsync(client, cookie);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Fact]
    public async Task Me_requires_a_valid_token()
    {
        using var client = factory.CreateHttpsClient();
        var (token, _) = await LoginOkAsync(client, ApiFactory.AdminEmail, ApiFactory.AdminPassword);

        using var anonymous = await client.GetAsync(new Uri("/api/v1/auth/me", UriKind.Relative));
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        using var tampered = await client.SendAsync(Authorized(HttpMethod.Get, "/api/v1/auth/me", Tamper(token.AccessToken)));
        Assert.Equal(HttpStatusCode.Unauthorized, tampered.StatusCode);

        using var ok = await client.SendAsync(Authorized(HttpMethod.Get, "/api/v1/auth/me", token.AccessToken));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal(ApiFactory.AdminEmail, (await ok.Content.ReadFromJsonAsync<UserDto>(Json))!.Email);
    }

    [Fact]
    public async Task Unsigned_alg_none_token_is_rejected()
    {
        using var client = factory.CreateHttpsClient();
        var (token, _) = await LoginOkAsync(client, ApiFactory.AdminEmail, ApiFactory.AdminPassword);
        var payload = token.AccessToken.Split('.')[1];
        var unsigned = $"{Base64Url("{\"alg\":\"none\",\"typ\":\"JWT\"}")}.{payload}.";

        using var response = await client.SendAsync(Authorized(HttpMethod.Get, "/api/v1/auth/me", unsigned));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Only_admins_can_create_users()
    {
        using var client = factory.CreateHttpsClient();
        var (admin, _) = await LoginOkAsync(client, ApiFactory.AdminEmail, ApiFactory.AdminPassword);
        await CreateUserAsync(client, admin.AccessToken, "investigator@chaintrace.test", "Investigator", "investigator-password");
        var (investigator, _) = await LoginOkAsync(client, "investigator@chaintrace.test", "investigator-password");

        using var forbidden = await client.SendAsync(Authorized(HttpMethod.Post, "/api/v1/users", investigator.AccessToken,
            new { email = "x@chaintrace.test", displayName = "X", role = "Admin", password = "another-long-password" }));
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [Fact]
    public async Task Create_user_validates_input()
    {
        using var client = factory.CreateHttpsClient();
        var (admin, _) = await LoginOkAsync(client, ApiFactory.AdminEmail, ApiFactory.AdminPassword);

        using var weak = await client.SendAsync(Authorized(HttpMethod.Post, "/api/v1/users", admin.AccessToken,
            new { email = "weak@chaintrace.test", displayName = "W", role = "Investigator", password = "short" }));
        using var badEmail = await client.SendAsync(Authorized(HttpMethod.Post, "/api/v1/users", admin.AccessToken,
            new { email = "not-an-email", displayName = "W", role = "Investigator", password = "long-enough-password" }));
        using var duplicate = await client.SendAsync(Authorized(HttpMethod.Post, "/api/v1/users", admin.AccessToken,
            new { email = ApiFactory.AdminEmail, displayName = "W", role = "Investigator", password = "long-enough-password" }));

        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badEmail.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
    }

    private static async Task CreateUserAsync(HttpClient client, string adminToken, string email, string role, string password = "default-test-password")
    {
        using var response = await client.SendAsync(Authorized(HttpMethod.Post, "/api/v1/users", adminToken,
            new { email, displayName = "Test user", role, password }));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private static async Task<string?> TitleOf(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("title").GetString();

    private static string Tamper(string jwt)
    {
        var parts = jwt.Split('.');
        var signature = parts[2].ToCharArray();
        signature[0] = signature[0] == 'A' ? 'B' : 'A';
        return $"{parts[0]}.{parts[1]}.{new string(signature)}";
    }

    private static string Base64Url(string text) =>
        Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(text)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
