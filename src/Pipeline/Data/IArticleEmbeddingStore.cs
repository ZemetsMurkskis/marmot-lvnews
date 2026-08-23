namespace Pipeline.Data;

public interface IArticleEmbeddingStore
{
    Task<IReadOnlyList<ArticleForEmbedding>> GetArticlesWithoutEmbeddingsAsync(int limit, CancellationToken ct);
    Task<int> CountArticlesWithEmbeddingsAsync(CancellationToken ct);
    Task<int> CountArticlesWithoutEmbeddingsAsync(CancellationToken ct);
    Task SaveEmbeddingBatchAsync(
        IReadOnlyList<(long ArticleId, float[] Vector, string Model)> batch,
        CancellationToken ct);
}
