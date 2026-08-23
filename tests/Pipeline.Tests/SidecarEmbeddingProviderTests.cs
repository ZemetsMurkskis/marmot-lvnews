using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Pipeline.Embeddings;
using Serilog;

namespace Pipeline.Tests;

public class SidecarEmbeddingProviderTests
{
    private static ILogger SilentLogger() => new LoggerConfiguration().CreateLogger();

    private static SidecarEmbeddingProvider MakeProvider(HttpMessageHandler handler)
    {
        var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:8000") };
        return new SidecarEmbeddingProvider(http, SilentLogger());
    }

    [Fact]
    public async Task Returns_vectors_from_sidecar()
    {
        const string json = """{"vectors":[[0.1,0.2,0.3],[0.4,0.5,0.6]]}""";
        var provider = MakeProvider(new StaticJsonHandler(json));

        var vectors = await provider.EmbedBatchAsync(["text one", "text two"], CancellationToken.None);

        Assert.Equal(2, vectors.Count);
        Assert.Equal(3, vectors[0].Length);
        Assert.Equal(0.1f, vectors[0][0], precision: 5);
        Assert.Equal(0.5f, vectors[1][1], precision: 5);
    }

    [Fact]
    public async Task Single_EmbedAsync_returns_first_vector()
    {
        const string json = """{"vectors":[[1.0,2.0]]}""";
        var provider = MakeProvider(new StaticJsonHandler(json));

        var vector = await provider.EmbedAsync("hello", CancellationToken.None);

        Assert.Equal(2, vector.Length);
        Assert.Equal(1.0f, vector[0], precision: 5);
    }

    [Fact]
    public async Task Throws_on_vector_count_mismatch()
    {
        const string json = """{"vectors":[[1.0,2.0]]}""";
        var provider = MakeProvider(new StaticJsonHandler(json));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => provider.EmbedBatchAsync(["a", "b"], CancellationToken.None));
    }

    [Fact]
    public async Task Throws_on_server_error()
    {
        var provider = MakeProvider(new StatusCodeHandler(HttpStatusCode.InternalServerError));

        await Assert.ThrowsAsync<HttpRequestException>(
            () => provider.EmbedBatchAsync(["text"], CancellationToken.None));
    }

    [Fact]
    public async Task Posts_to_embed_endpoint_with_texts_array()
    {
        string? capturedBody = null;
        var provider = MakeProvider(new CapturingHandler(
            body => capturedBody = body,
            """{"vectors":[[0.0]]}"""));

        await provider.EmbedBatchAsync(["my article"], CancellationToken.None);

        Assert.NotNull(capturedBody);
        using var doc = JsonDocument.Parse(capturedBody!);
        var texts = doc.RootElement.GetProperty("texts");
        Assert.Equal(JsonValueKind.Array, texts.ValueKind);
        Assert.Equal("my article", texts[0].GetString());
    }

    // ── helpers ────────────────────────────────────────────────────────────

    private sealed class StaticJsonHandler(string json) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
            return Task.FromResult(response);
        }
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
            var body = request.Content != null
                ? await request.Content.ReadAsStringAsync(cancellationToken)
                : "";
            capture(body);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseJson, Encoding.UTF8, "application/json")
            };
        }
    }
}
