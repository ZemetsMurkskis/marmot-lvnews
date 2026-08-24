using System.Net;
using System.Text;
using System.Text.Json;
using Pipeline.Clustering;
using Serilog;

namespace Pipeline.Tests;

public class HaikuMergeVerifierTests
{
    private static ILogger SilentLogger() => new LoggerConfiguration().CreateLogger();

    private static HaikuMergeVerifier MakeVerifier(HttpMessageHandler handler)
    {
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.anthropic.com") };
        return new HaikuMergeVerifier(http, SilentLogger());
    }

    private static string ApiResponse(string answer) =>
        """{"content":[{"type":"text","text":"ANSWER"}],"usage":{"input_tokens":50,"output_tokens":2}}"""
            .Replace("ANSWER", answer);

    [Theory]
    [InlineData("yes", true)]
    [InlineData("Yes", true)]
    [InlineData("Yes.", true)]
    [InlineData("no", false)]
    [InlineData("No.", false)]
    [InlineData("maybe", false)]     // anything unclear is a conservative no
    [InlineData("", false)]
    public async Task Parses_answer_conservatively(string answer, bool expected)
    {
        var verifier = MakeVerifier(new StaticJsonHandler(ApiResponse(answer)));

        var result = await verifier.IsSameEventAsync("Item A", "Item B", CancellationToken.None);

        Assert.Equal(expected, result);
    }

    [Fact]
    public async Task Throws_on_api_error()
    {
        var verifier = MakeVerifier(new StatusCodeHandler(HttpStatusCode.InternalServerError));

        await Assert.ThrowsAsync<HttpRequestException>(
            () => verifier.IsSameEventAsync("A", "B", CancellationToken.None));
    }

    [Fact]
    public async Task Sends_haiku_model_and_both_items()
    {
        string? capturedBody = null;
        var verifier = MakeVerifier(new CapturingHandler(
            body => capturedBody = body, ApiResponse("yes")));

        await verifier.IsSameEventAsync(
            "Rīgā atklāts jauns tilts", "В Риге открыт новый мост", CancellationToken.None);

        Assert.NotNull(capturedBody);
        using var doc = JsonDocument.Parse(capturedBody!);
        var root = doc.RootElement;
        Assert.Equal("claude-haiku-4-5", root.GetProperty("model").GetString());
        var content = root.GetProperty("messages")[0].GetProperty("content").GetString()!;
        Assert.Contains("Rīgā atklāts jauns tilts", content);
        Assert.Contains("В Риге открыт новый мост", content);
    }

    // ── helpers ────────────────────────────────────────────────────────────

    private sealed class StaticJsonHandler(string json) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
    }

    private sealed class StatusCodeHandler(HttpStatusCode code) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(code));
    }

    private sealed class CapturingHandler(Action<string> capture, string responseJson)
        : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            capture(request.Content != null
                ? await request.Content.ReadAsStringAsync(cancellationToken)
                : "");
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseJson, Encoding.UTF8, "application/json")
            };
        }
    }
}
