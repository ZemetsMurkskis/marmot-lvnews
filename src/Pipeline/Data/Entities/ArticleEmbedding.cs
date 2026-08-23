using Pgvector;

namespace Pipeline.Data.Entities;

/// <summary>
/// The embedding vector for an article's <c>title + lede</c>, stored in pgvector.
/// One-to-one with <see cref="Article"/>. Dimension 1024 (intfloat/multilingual-e5-large-instruct).
/// </summary>
public class ArticleEmbedding
{
    public long ArticleId { get; set; }
    public Article Article { get; set; } = null!;

    /// <summary>Mapped to <c>vector(1024)</c>.</summary>
    public Vector Embedding { get; set; } = null!;

    /// <summary>Embedding model identifier (logged for auditing).</summary>
    public string? Model { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
