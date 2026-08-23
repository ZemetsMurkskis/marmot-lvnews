using System.Net.Http.Json;
using Serilog;

namespace Pipeline.Embeddings;

/// <summary>
/// Calls the local Python FastAPI sidecar at tools/embed-service/.
/// POST /embed: {texts:[...]} → {vectors:[[...]]}.
/// Swap for an ONNX in-process provider without touching any callers.
/// </summary>
public sealed class SidecarEmbeddingProvider : IEmbeddingProvider
{
    private readonly HttpClient _http;
    private readonly ILogger _logger;

    public string ModelId => "multilingual-e5-large-instruct";

    public SidecarEmbeddingProvider(HttpClient http, ILogger logger)
    {
        _http = http;
        _logger = logger;
    }

    public async Task<float[]> EmbedAsync(string text, CancellationToken ct)
    {
        var batch = await EmbedBatchAsync([text], ct);
        return batch[0];
    }

    public async Task<IReadOnlyList<float[]>> EmbedBatchAsync(
        IReadOnlyList<string> texts, CancellationToken ct)
    {
        _logger.Information(
            "Embedding: model={Model} texts={Count} purpose=clustering",
            ModelId, texts.Count);

        var response = await _http.PostAsJsonAsync("/embed", new { texts }, ct);
        response.EnsureSuccessStatusCode();

        var result = await response.Content.ReadFromJsonAsync<EmbedResponse>(
            cancellationToken: ct)
            ?? throw new InvalidOperationException("Embed sidecar returned null body");

        if (result.Vectors.Count != texts.Count)
            throw new InvalidOperationException(
                $"Embed sidecar returned {result.Vectors.Count} vectors for {texts.Count} inputs");

        return result.Vectors;
    }

    private sealed class EmbedResponse
    {
        public List<float[]> Vectors { get; set; } = [];
    }
}
