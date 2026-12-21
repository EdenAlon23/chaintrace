using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ChainTrace.IntegrationTests.Infrastructure;

/// <summary>Small helpers that speak the auth API the way the SPA will.</summary>
public static class AuthClient
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public sealed record TokenResponse(string AccessToken, DateTimeOffset ExpiresAt, UserDto User);
    public sealed record UserDto(Guid Id, string Email, string DisplayName, string Role);

    public static Task<HttpResponseMessage> LoginAsync(HttpClient client, string email, string password) =>
        client.PostAsJsonAsync("/api/v1/auth/login", new { email, password });

    public static async Task<(TokenResponse Token, string RefreshCookie)> LoginOkAsync(HttpClient client, string email, string password)
    {
        using var response = await LoginAsync(client, email, password);
        response.EnsureSuccessStatusCode();
        return ((await response.Content.ReadFromJsonAsync<TokenResponse>(Json))!, RefreshCookieValue(response)!);
    }

    public static Task<HttpResponseMessage> RefreshAsync(HttpClient client, string? refreshCookie, bool withCsrfHeader = true)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh");
        if (refreshCookie is not null)
        {
            request.Headers.Add("Cookie", $"__Secure-ct_refresh={refreshCookie}");
        }

        if (withCsrfHeader)
        {
            request.Headers.Add("X-Requested-With", "ChainTrace");
        }

        return client.SendAsync(request);
    }

    public static HttpRequestMessage Authorized(HttpMethod method, string url, string accessToken, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: Json);
        }

        return request;
    }

    public static string? RefreshSetCookie(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.FirstOrDefault(value => value.StartsWith("__Secure-ct_refresh=", StringComparison.Ordinal))
            : null;

    public static string? RefreshCookieValue(HttpResponseMessage response) =>
        RefreshSetCookie(response)?.Split(';')[0]["__Secure-ct_refresh=".Length..];
}
