using System.Text.Json;
using System.Text.Json.Nodes;
using ChainTrace.IntegrationTests.Infrastructure;

namespace ChainTrace.IntegrationTests;

/// <summary>
/// The web client's types are generated from web/openapi/chaintrace-v1.json. This test fails when
/// the API's contract no longer matches that file, so the frontend cannot silently drift.
/// To update: set CHAINTRACE_UPDATE_OPENAPI=1, run this test, then `npm run gen:api` in web/.
/// </summary>
public class OpenApiContractTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Committed_openapi_document_matches_the_api()
    {
        using var client = factory.CreateHttpsClient();
        var live = JsonNode.Parse(await client.GetStringAsync(new Uri("/openapi/v1.json", UriKind.Relative)))!.AsObject();
        live["servers"] = new JsonArray(); // the test server's URL is not part of the contract

        var path = Path.Combine(RepositoryRoot(), "web", "openapi", "chaintrace-v1.json");
        if (Environment.GetEnvironmentVariable("CHAINTRACE_UPDATE_OPENAPI") == "1")
        {
            var options = new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
            await File.WriteAllTextAsync(path, live.ToJsonString(options) + "\n");
        }

        var committed = JsonNode.Parse(await File.ReadAllTextAsync(path));
        Assert.True(
            JsonNode.DeepEquals(live, committed),
            "web/openapi/chaintrace-v1.json is out of date. Run this test with CHAINTRACE_UPDATE_OPENAPI=1, then `npm run gen:api` in web/.");
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ChainTrace.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Repository root (ChainTrace.slnx) not found.");
    }
}
