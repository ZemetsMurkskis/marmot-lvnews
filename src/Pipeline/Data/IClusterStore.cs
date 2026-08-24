namespace Pipeline.Data;

/// <summary>Persistence surface for the clustering pass (Phase 2b).</summary>
public interface IClusterStore
{
    /// <summary>
    /// Articles with an embedding but no cluster membership, oldest first.
    /// The clustering engine processes them chronologically.
    /// </summary>
    Task<IReadOnlyList<ArticleForClustering>> GetUnclusteredArticlesAsync(CancellationToken ct);

    /// <summary>
    /// The nearest already-clustered article (cosine kNN via pgvector) whose publish
    /// time is within ±<paramref name="windowHours"/> of the candidate's. Null when no
    /// clustered article exists in the window.
    /// </summary>
    Task<ClusterNeighbor?> GetNearestClusteredNeighborAsync(
        long articleId, DateTimeOffset articleTime, int windowHours, CancellationToken ct);

    /// <summary>Creates a new cluster containing only this article; returns the cluster id.</summary>
    Task<int> CreateClusterAsync(long articleId, CancellationToken ct);

    /// <summary>Adds an article to an existing cluster (no-op if already a member).</summary>
    Task AddToClusterAsync(int clusterId, long articleId, CancellationToken ct);

    /// <summary>
    /// Phase 2: candidate merges between distinct clusters, one row per cluster pair,
    /// carrying the minimum inter-cluster distance and the closest cross-cluster article
    /// pair. Only pairs at or below <paramref name="maxDistance"/> (the gray-band ceiling)
    /// are returned — anything further can never merge. Uses pgvector kNN (HNSW index),
    /// not naive O(n²) pairwise. Ordered by distance ascending.
    /// </summary>
    Task<IReadOnlyList<ClusterMergeCandidate>> GetClusterMergeCandidatesAsync(
        int windowHours, double maxDistance, CancellationToken ct);

    /// <summary>
    /// Merges <paramref name="sourceClusterId"/> into <paramref name="targetClusterId"/>:
    /// reassigns all members, then deletes the now-empty source cluster. Idempotent.
    /// </summary>
    Task MergeClustersAsync(int targetClusterId, int sourceClusterId, CancellationToken ct);
}
