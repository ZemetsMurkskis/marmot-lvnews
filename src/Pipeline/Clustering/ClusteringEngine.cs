using Pipeline.Data;
using Serilog;

namespace Pipeline.Clustering;

/// <summary>
/// Greedy agglomerative clustering over a sliding time window, cross-language
/// (LV and RU coverage of one event share a cluster — embeddings are multilingual,
/// so no language gating). Conservative by design: a missed merge is acceptable,
/// a wrong merge is not.
///
/// Two phases:
///   1. <see cref="AssignAsync"/> — per-article: each article joins its nearest existing
///      cluster or starts a new one (single linkage against the nearest clustered article).
///   2. <see cref="MergeClustersAsync"/> — cluster-level: clusters whose minimum
///      inter-cluster distance is mergeable are combined. This catches cross-language
///      splits of dense stories that phase 1 structurally cannot (a minority-language
///      article always has a closer same-language sibling, so its cross-language link is
///      never the "nearest neighbour" that gets tested).
///
/// Merge decision on cosine distance d (single linkage):
///   d &lt; GrayBandLow             → merge (clearly same event, no verifier)
///   d &gt; GrayBandHigh            → keep apart (clearly distinct, no verifier)
///   GrayBandLow ≤ d ≤ GrayBandHigh → verifier arbitrates when configured; otherwise
///                                    threshold alone: merge iff d ≤ ClusterCosineThreshold
/// A verifier failure counts as "no" (conservative).
/// </summary>
public sealed class ClusteringEngine
{
    private readonly IClusterStore _store;
    private readonly IMergeVerifier? _verifier;
    private readonly ClusteringOptions _options;
    private readonly ILogger _logger;

    public ClusteringEngine(
        IClusterStore store,
        IMergeVerifier? verifier,
        ClusteringOptions options,
        ILogger logger)
    {
        _store = store;
        _verifier = verifier;
        _options = options;
        _logger = logger;
    }

    public sealed record AssignResult(int Clustered, int Merged, int NewClusters, int Filtered, int VerifierCalls);

    public sealed record MergeResult(int ClustersMerged, int VerifierCalls);

    // ── Phase 1: per-article assignment ─────────────────────────────────────

    public async Task<AssignResult> AssignAsync(CancellationToken ct)
    {
        var articles = await _store.GetUnclusteredArticlesAsync(ct);
        int merged = 0, created = 0, filtered = 0, verifierCalls = 0;

        foreach (var article in articles)
        {
            if (TelegramPreFilter.ShouldExclude(article, _options))
            {
                filtered++;
                _logger.Debug("cluster: article {Id} excluded by Telegram pre-filter", article.Id);
                continue;
            }

            var neighbor = await _store.GetNearestClusteredNeighborAsync(
                article.Id, article.PublishedAt, _options.WindowHours, ct);

            bool shouldMerge = false, usedVerifier = false;
            if (neighbor is not null)
            {
                (shouldMerge, usedVerifier) = await DecideAsync(
                    neighbor.Distance,
                    () => BuildItem(article.Title, article.Lede),
                    () => BuildItem(neighbor.Title, neighbor.Lede),
                    ct);
            }
            if (usedVerifier) verifierCalls++;

            if (shouldMerge)
            {
                await _store.AddToClusterAsync(neighbor!.ClusterId, article.Id, ct);
                merged++;
                _logger.Information(
                    "cluster: article {Id} merged into cluster {ClusterId} (distance {Distance:F4}{Via})",
                    article.Id, neighbor.ClusterId, neighbor.Distance,
                    usedVerifier ? ", verifier-approved" : "");
            }
            else
            {
                var clusterId = await _store.CreateClusterAsync(article.Id, ct);
                created++;
                _logger.Debug("cluster: article {Id} starts new cluster {ClusterId}", article.Id, clusterId);
            }
        }

        return new AssignResult(merged + created, merged, created, filtered, verifierCalls);
    }

    // ── Phase 2: cluster-level agglomerative merge ──────────────────────────

    public async Task<MergeResult> MergeClustersAsync(CancellationToken ct)
    {
        // Fetch all mergeable cluster pairs (min inter-cluster distance ≤ gray-band ceiling),
        // ascending. Union-find collapses transitive merges (A–B then A–C) in one sweep.
        var candidates = await _store.GetClusterMergeCandidatesAsync(
            _options.WindowHours, _options.GrayBandHigh, ct);

        var parent = new Dictionary<int, int>();
        int Find(int x)
        {
            if (!parent.TryGetValue(x, out var p) || p == x) { parent[x] = x; return x; }
            var root = Find(p);
            parent[x] = root;
            return root;
        }

        int mergedCount = 0, verifierCalls = 0;

        foreach (var c in candidates)
        {
            var rootA = Find(c.ClusterA);
            var rootB = Find(c.ClusterB);
            if (rootA == rootB) continue; // already unified via a closer pair

            var (shouldMerge, usedVerifier) = await DecideAsync(
                c.Distance,
                () => BuildItem(c.TitleA, c.LedeA),
                () => BuildItem(c.TitleB, c.LedeB),
                ct);
            if (usedVerifier) verifierCalls++;

            if (!shouldMerge) continue;

            var target = Math.Min(rootA, rootB);
            var source = Math.Max(rootA, rootB);
            parent[source] = target;
            await _store.MergeClustersAsync(target, source, ct);
            mergedCount++;
            _logger.Information(
                "cluster: merged cluster {Source} into {Target} (distance {Distance:F4}{Via})",
                source, target, c.Distance, usedVerifier ? ", verifier-approved" : "");
        }

        return new MergeResult(mergedCount, verifierCalls);
    }

    // ── shared decision ─────────────────────────────────────────────────────

    private async Task<(bool Merge, bool UsedVerifier)> DecideAsync(
        double distance, Func<string> itemA, Func<string> itemB, CancellationToken ct)
    {
        if (distance < _options.GrayBandLow)
            return (true, false);

        if (distance > _options.GrayBandHigh)
            return (false, false);

        if (_verifier is null)
            return (distance <= _options.ClusterCosineThreshold, false);

        try
        {
            var same = await _verifier.IsSameEventAsync(itemA(), itemB(), ct);
            return (same, true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.Warning(ex,
                "cluster: verifier failed (distance {Distance:F4}) — not merging", distance);
            return (false, true);
        }
    }

    private static string BuildItem(string title, string? lede) =>
        string.IsNullOrEmpty(lede) ? title : $"{title}\n{lede}";
}
