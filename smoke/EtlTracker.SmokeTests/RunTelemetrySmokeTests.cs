using System.Net;
using System.Text.Json;

namespace EtlTracker.SmokeTests;

public sealed class RunTelemetrySmokeTests
{
    private static readonly Uri BaseUri = new(
        Environment.GetEnvironmentVariable("SMOKE_BASE_URL") ?? "http://localhost:5012/");

    private static readonly HttpClient HttpClient = new()
    {
        BaseAddress = BaseUri,
        Timeout = TimeSpan.FromSeconds(10)
    };

    [Fact]
    public async Task GetHealth_ReturnsOkAndHealthyStatus()
    {
        using var response = await HttpClient.GetAsync("health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var jsonDoc = await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync());

        var root = jsonDoc.RootElement;
        Assert.Equal("Healthy", root.GetProperty("status").GetString());
        Assert.Equal("Reachable", root.GetProperty("database").GetString());
    }

    [Fact]
    public async Task GetRun_WhenRunDoesNotExist_ReturnsNotFound()
    {
        var missingRunId = Guid.NewGuid();

        using var response = await HttpClient.GetAsync($"api/runs/{missingRunId}");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task PostRun_ThenGetRun_ReturnsCreatedAndPersistedData()
    {
        var runId = Guid.NewGuid();
        var payload = new
        {
            runId,
            pipelineName = "smoke-test",
            sourceSystem = "xunit",
            environment = "Development"
        };

        using var postResponse = await HttpClient.PostAsJsonAsync("api/runs", payload);
        Assert.Equal(HttpStatusCode.Created, postResponse.StatusCode);

        using var getResponse = await HttpClient.GetAsync($"api/runs/{runId}");
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);

        using var jsonDoc = await JsonDocument.ParseAsync(
            await getResponse.Content.ReadAsStreamAsync());

        var root = jsonDoc.RootElement;
        Assert.Equal(runId.ToString(), root.GetProperty("runId").GetString(), ignoreCase: true);
        Assert.Equal("smoke-test", root.GetProperty("pipelineName").GetString());
        Assert.Equal("xunit", root.GetProperty("sourceSystem").GetString());
    }
}