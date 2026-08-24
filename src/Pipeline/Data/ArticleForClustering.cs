namespace Pipeline.Data;

/// <summary>An unclustered article eligible for clustering (has an embedding).</summary>
public sealed record ArticleForClustering(
    long Id,
    string Title,
    string? Lede,
    string SourceType,
    DateTimeOffset PublishedAt);

/// <summary>
/// An already-clustered article near a candidate in embedding space.
/// <paramref name="Distance"/> is pgvector cosine distance (0 = identical).
/// </summary>
public sealed record ClusterNeighbor(
    long ArticleId,
    int ClusterId,
    double Distance,
    string Title,
    string? Lede);

/// <summary>
/// A candidate merge between two existing clusters (phase 2). <paramref name="Distance"/>
/// is the minimum inter-cluster cosine distance (single linkage); the two title/lede pairs
/// are the specific closest cross-cluster articles — the most relevant text for the verifier.
/// <paramref name="ClusterA"/> &lt; <paramref name="ClusterB"/> by convention.
/// </summary>
public sealed record ClusterMergeCandidate(
    int ClusterA,
    int ClusterB,
    double Distance,
    string TitleA,
    string? LedeA,
    string TitleB,
    string? LedeB);
