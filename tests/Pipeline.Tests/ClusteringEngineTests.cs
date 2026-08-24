using Pipeline.Clustering;
using Pipeline.Data;
using Serilog;

namespace Pipeline.Tests;

public class ClusteringEngineTests
{
    private static ILogger SilentLogger() => new LoggerConfiguration().CreateLogger();

    private static readonly ClusteringOptions Options = new();
    // Defaults under test: threshold 0.08, gray band [0.07, 0.12], window 48h.

    private static ArticleForClustering Article(long id, string title = "Title") =>
        new(id, title, "Lede text long enough to not matter here", "rss", DateTimeOffset.UtcNow);

    private static ClusterNeighbor Neighbor(double distance, int clusterId = 10) =>
        new(99, clusterId, distance, "Neighbor title", "Neighbor lede");

    private static ClusteringEngine Engine(
        FakeClusterStore store, IMergeVerifier? verifier = null) =>
        new(store, verifier, Options, SilentLogger());

    // ── threshold-only decisions ───────────────────────────────────────────

    [Fact]
    public async Task Clearly_close_pair_merges_without_verifier()
    {
        var verifier = new FakeVerifier(answer: false); // would say no if asked
        var store = new FakeClusterStore([Article(1)], Neighbor(0.03));

        await Engine(store, verifier).AssignAsync(CancellationToken.None);

        Assert.Equal(0, verifier.Calls);
        Assert.Equal([(10, 1L)], store.Added);
        Assert.Empty(store.NewClusters);
    }

    [Fact]
    public async Task Clearly_far_pair_gets_new_cluster_without_verifier()
    {
        var verifier = new FakeVerifier(answer: true); // would say yes if asked
        var store = new FakeClusterStore([Article(1)], Neighbor(0.30));

        await Engine(store, verifier).AssignAsync(CancellationToken.None);

        Assert.Equal(0, verifier.Calls);
        Assert.Empty(store.Added);
        Assert.Equal([1L], store.NewClusters);
    }

    [Fact]
    public async Task No_neighbor_starts_new_cluster()
    {
        var store = new FakeClusterStore([Article(1)], neighbor: null);

        var result = await Engine(store).AssignAsync(CancellationToken.None);

        Assert.Equal([1L], store.NewClusters);
        Assert.Equal(1, result.NewClusters);
    }

    // ── gray band with verifier ────────────────────────────────────────────

    [Fact]
    public async Task Gray_band_merge_approved_by_verifier()
    {
        var verifier = new FakeVerifier(answer: true);
        var store = new FakeClusterStore([Article(1)], Neighbor(0.10));

        var result = await Engine(store, verifier).AssignAsync(CancellationToken.None);

        Assert.Equal(1, verifier.Calls);
        Assert.Equal([(10, 1L)], store.Added);
        Assert.Equal(1, result.VerifierCalls);
    }

    [Fact]
    public async Task Gray_band_merge_rejected_by_verifier()
    {
        var verifier = new FakeVerifier(answer: false);
        // 0.075 is below the 0.08 threshold — verifier still overrides in the gray band.
        var store = new FakeClusterStore([Article(1)], Neighbor(0.075));

        await Engine(store, verifier).AssignAsync(CancellationToken.None);

        Assert.Equal(1, verifier.Calls);
        Assert.Empty(store.Added);
        Assert.Equal([1L], store.NewClusters);
    }

    [Fact]
    public async Task Verifier_failure_is_conservative_no_merge()
    {
        var verifier = new FakeVerifier(throwOnCall: true);
        var store = new FakeClusterStore([Article(1)], Neighbor(0.10));

        await Engine(store, verifier).AssignAsync(CancellationToken.None);

        Assert.Empty(store.Added);
        Assert.Equal([1L], store.NewClusters);
    }

    // ── gray band without verifier: threshold alone ────────────────────────

    [Fact]
    public async Task Gray_band_without_verifier_uses_threshold()
    {
        var below = new FakeClusterStore([Article(1)], Neighbor(0.075)); // <= 0.08
        await Engine(below).AssignAsync(CancellationToken.None);
        Assert.Equal([(10, 1L)], below.Added);

        var above = new FakeClusterStore([Article(1)], Neighbor(0.085)); // > 0.08
        await Engine(above).AssignAsync(CancellationToken.None);
        Assert.Empty(above.Added);
        Assert.Equal([1L], above.NewClusters);
    }

    // ── pre-filter integration ─────────────────────────────────────────────

    [Fact]
    public async Task Filtered_telegram_post_is_skipped_entirely()
    {
        var urlOnly = new ArticleForClustering(
            1, "https://instagram.com/p/abc", null, "telegram", DateTimeOffset.UtcNow);
        var store = new FakeClusterStore([urlOnly], Neighbor(0.01));

        var result = await Engine(store).AssignAsync(CancellationToken.None);

        Assert.Empty(store.Added);
        Assert.Empty(store.NewClusters);
        Assert.Equal(1, result.Filtered);
        Assert.Equal(0, result.Clustered);
    }

    [Fact]
    public async Task Counts_are_reported_correctly()
    {
        var store = new FakeClusterStore(
            [Article(1), Article(2)],
            Neighbor(0.03)); // both merge

        var result = await Engine(store).AssignAsync(CancellationToken.None);

        Assert.Equal(2, result.Clustered);
        Assert.Equal(2, result.Merged);
        Assert.Equal(0, result.NewClusters);
    }

    // ── phase 2: cluster merge ─────────────────────────────────────────────

    private static ClusterMergeCandidate Candidate(int a, int b, double distance) =>
        new(a, b, distance, $"Title {a}", $"Lede {a}", $"Title {b}", $"Lede {b}");

    private static FakeClusterStore MergeStore(params ClusterMergeCandidate[] candidates) =>
        new([], neighbor: null, candidates);

    [Fact]
    public async Task Clearly_close_cluster_pair_merges_without_verifier()
    {
        var verifier = new FakeVerifier(answer: false); // would say no if asked
        var store = MergeStore(Candidate(70, 73, 0.03));

        var result = await Engine(store, verifier).MergeClustersAsync(CancellationToken.None);

        Assert.Equal(0, verifier.Calls);
        Assert.Equal([(70, 73)], store.Merges); // lower id is target
        Assert.Equal(1, result.ClustersMerged);
    }

    [Fact]
    public async Task Gray_band_cluster_pair_merges_when_verifier_approves()
    {
        var verifier = new FakeVerifier(answer: true);
        var store = MergeStore(Candidate(70, 73, 0.0767)); // the real drone-story distance

        var result = await Engine(store, verifier).MergeClustersAsync(CancellationToken.None);

        Assert.Equal(1, verifier.Calls);
        Assert.Equal([(70, 73)], store.Merges);
        Assert.Equal(1, result.VerifierCalls);
    }

    [Fact]
    public async Task Gray_band_cluster_pair_stays_split_when_verifier_rejects()
    {
        var verifier = new FakeVerifier(answer: false);
        var store = MergeStore(Candidate(70, 73, 0.10));

        await Engine(store, verifier).MergeClustersAsync(CancellationToken.None);

        Assert.Equal(1, verifier.Calls);
        Assert.Empty(store.Merges);
    }

    [Fact]
    public async Task Gray_band_without_verifier_merges_below_threshold()
    {
        // 0.0767 <= 0.08 threshold — this is why the drone story merges even with no API key.
        var below = MergeStore(Candidate(70, 73, 0.0767));
        await Engine(below).MergeClustersAsync(CancellationToken.None);
        Assert.Equal([(70, 73)], below.Merges);

        var above = MergeStore(Candidate(70, 73, 0.09)); // > 0.08
        await Engine(above).MergeClustersAsync(CancellationToken.None);
        Assert.Empty(above.Merges);
    }

    [Fact]
    public async Task Transitive_pairs_collapse_via_union_find()
    {
        // A–B and B–C both close; A–C also present. Two merges, the third is a no-op
        // because A and C are already unified.
        var store = MergeStore(
            Candidate(10, 20, 0.02),
            Candidate(20, 30, 0.03),
            Candidate(10, 30, 0.04));

        var result = await Engine(store).MergeClustersAsync(CancellationToken.None);

        Assert.Equal(2, result.ClustersMerged);
        Assert.Equal(2, store.Merges.Count);
        Assert.All(store.Merges, m => Assert.Equal(10, m.Target)); // all collapse into 10
    }

    [Fact]
    public async Task No_candidates_is_a_noop()
    {
        var store = MergeStore();

        var result = await Engine(store).MergeClustersAsync(CancellationToken.None);

        Assert.Equal(0, result.ClustersMerged);
        Assert.Empty(store.Merges);
    }

    // ── fakes ──────────────────────────────────────────────────────────────

    private sealed class FakeClusterStore(
        IReadOnlyList<ArticleForClustering> articles,
        ClusterNeighbor? neighbor,
        IReadOnlyList<ClusterMergeCandidate>? mergeCandidates = null)
        : IClusterStore
    {
        private int _nextClusterId = 100;

        public List<(int ClusterId, long ArticleId)> Added { get; } = [];
        public List<long> NewClusters { get; } = [];
        public List<(int Target, int Source)> Merges { get; } = [];

        public Task<IReadOnlyList<ArticleForClustering>> GetUnclusteredArticlesAsync(
            CancellationToken ct) => Task.FromResult(articles);

        public Task<ClusterNeighbor?> GetNearestClusteredNeighborAsync(
            long articleId, DateTimeOffset articleTime, int windowHours, CancellationToken ct) =>
            Task.FromResult(neighbor);

        public Task<int> CreateClusterAsync(long articleId, CancellationToken ct)
        {
            NewClusters.Add(articleId);
            return Task.FromResult(_nextClusterId++);
        }

        public Task AddToClusterAsync(int clusterId, long articleId, CancellationToken ct)
        {
            Added.Add((clusterId, articleId));
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<ClusterMergeCandidate>> GetClusterMergeCandidatesAsync(
            int windowHours, double maxDistance, CancellationToken ct) =>
            Task.FromResult(mergeCandidates ?? []);

        public Task MergeClustersAsync(int targetClusterId, int sourceClusterId, CancellationToken ct)
        {
            Merges.Add((targetClusterId, sourceClusterId));
            return Task.CompletedTask;
        }
    }

    private sealed class FakeVerifier(bool answer = false, bool throwOnCall = false)
        : IMergeVerifier
    {
        public int Calls { get; private set; }

        public Task<bool> IsSameEventAsync(string itemA, string itemB, CancellationToken ct)
        {
            Calls++;
            if (throwOnCall) throw new HttpRequestException("verifier unavailable");
            return Task.FromResult(answer);
        }
    }
}
