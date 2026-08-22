namespace Pipeline.Data.Entities;

/// <summary>
/// A single ingested article. <see cref="FullText"/> is INTERNAL-ONLY (used for
/// clustering) and must never be rendered, exported, or logged off-machine.
/// Public output is limited to headline + a &lt;=200-char lede, always linked to the origin.
/// </summary>
public class Article
{
    public long Id { get; set; }

    public int SourceId { get; set; }
    public Source Source { get; set; } = null!;

    /// <summary>Canonical article URL. Unique — the natural key for upsert.</summary>
    public string Url { get; set; } = null!;

    public string Title { get; set; } = null!;

    /// <summary>Short lede/summary. Rendered publicly, capped at 200 chars by the renderer.</summary>
    public string? Lede { get; set; }

    /// <summary>Full extracted body. INTERNAL-ONLY — never rendered or exported.</summary>
    public string? FullText { get; set; }

    /// <summary>Detected language (BCP-47-ish, e.g. <c>lv</c>, <c>ru</c>). Null until detected.</summary>
    public string? Lang { get; set; }

    public DateTimeOffset? PublishedAt { get; set; }

    public DateTimeOffset FetchedAt { get; set; }

    public ArticleEmbedding? Embedding { get; set; }

    public ICollection<ClusterMember> ClusterMemberships { get; set; } = new List<ClusterMember>();
}
