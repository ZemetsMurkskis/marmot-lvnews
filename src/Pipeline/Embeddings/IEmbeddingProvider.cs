namespace Pipeline.Embeddings;

public interface IEmbeddingProvider
{
    string ModelId { get; }
    Task<float[]> EmbedAsync(string text, CancellationToken ct);
    Task<IReadOnlyList<float[]>> EmbedBatchAsync(IReadOnlyList<string> texts, CancellationToken ct);
}
