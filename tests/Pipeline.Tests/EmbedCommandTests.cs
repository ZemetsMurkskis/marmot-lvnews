using Pipeline.Cli;
using Pipeline.Data;
using Pipeline.Embeddings;
using Serilog;

namespace Pipeline.Tests;

public class EmbedCommandTests
{
    private static ILogger SilentLogger() => new LoggerConfiguration().CreateLogger();

    private static CommandContext LiveContext() =>
        new(SilentLogger(), DryRun: false, Args: []);

    private static CommandContext DryRunContext() =>
        new(SilentLogger(), DryRun: true, Args: []);

    [Fact]
    public async Task Embeds_all_articles_without_embeddings()
    {
        var store = new FakeStore([
            new ArticleForEmbedding(1, "Title One", "Lede one"),
            new ArticleForEmbedding(2, "Title Two", "Lede two"),
        ]);
        var provider = new FakeProvider(dim: 4);
        var cmd = new EmbedCommand(provider, store);

        await cmd.ExecuteAsync(LiveContext(), CancellationToken.None);

        Assert.Equal(2, store.Saved.Count);
        Assert.Equal(1L, store.Saved[0].ArticleId);
        Assert.Equal(2L, store.Saved[1].ArticleId);
        Assert.Equal(4, store.Saved[0].Vector.Length);
    }

    [Fact]
    public async Task Null_lede_uses_title_only()
    {
        var store = new FakeStore([new ArticleForEmbedding(1, "My Title", null)]);
        var provider = new FakeProvider(dim: 2);
        var cmd = new EmbedCommand(provider, store);

        await cmd.ExecuteAsync(LiveContext(), CancellationToken.None);

        Assert.Single(provider.CapturedTexts);
        Assert.Equal("My Title", provider.CapturedTexts[0]);
    }

    [Fact]
    public async Task Non_null_lede_concatenates_title_and_lede()
    {
        var store = new FakeStore([new ArticleForEmbedding(1, "Title", "Lede text")]);
        var provider = new FakeProvider(dim: 2);
        var cmd = new EmbedCommand(provider, store);

        await cmd.ExecuteAsync(LiveContext(), CancellationToken.None);

        Assert.Equal("Title Lede text", provider.CapturedTexts[0]);
    }

    [Fact]
    public async Task Dry_run_does_not_call_provider_or_store()
    {
        var store = new FakeStore([new ArticleForEmbedding(1, "T", "L")]);
        var provider = new FakeProvider(dim: 2);
        var cmd = new EmbedCommand(provider, store);

        await cmd.ExecuteAsync(DryRunContext(), CancellationToken.None);

        Assert.Empty(provider.CapturedTexts);
        Assert.Empty(store.Saved);
    }

    [Fact]
    public async Task Empty_store_produces_no_embedding_calls()
    {
        var store = new FakeStore([]);
        var provider = new FakeProvider(dim: 2);
        var cmd = new EmbedCommand(provider, store);

        var exit = await cmd.ExecuteAsync(LiveContext(), CancellationToken.None);

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Empty(provider.CapturedTexts);
    }

    [Fact]
    public void BuildText_trims_empty_lede()
    {
        Assert.Equal("T", EmbedCommand.BuildText(new ArticleForEmbedding(1, "T", "")));
        Assert.Equal("T", EmbedCommand.BuildText(new ArticleForEmbedding(1, "T", null)));
        Assert.Equal("T L", EmbedCommand.BuildText(new ArticleForEmbedding(1, "T", "L")));
    }

    // ── fakes ──────────────────────────────────────────────────────────────

    private sealed class FakeStore(IEnumerable<ArticleForEmbedding> articles)
        : IArticleEmbeddingStore
    {
        private readonly Queue<ArticleForEmbedding> _queue = new(articles);
        public List<(long ArticleId, float[] Vector, string Model)> Saved { get; } = [];

        public Task<IReadOnlyList<ArticleForEmbedding>> GetArticlesWithoutEmbeddingsAsync(
            int limit, CancellationToken ct)
        {
            var batch = new List<ArticleForEmbedding>();
            while (batch.Count < limit && _queue.TryDequeue(out var item))
                batch.Add(item);
            return Task.FromResult<IReadOnlyList<ArticleForEmbedding>>(batch);
        }

        public Task<int> CountArticlesWithEmbeddingsAsync(CancellationToken ct) =>
            Task.FromResult(0);

        public Task<int> CountArticlesWithoutEmbeddingsAsync(CancellationToken ct) =>
            Task.FromResult(_queue.Count);

        public Task SaveEmbeddingBatchAsync(
            IReadOnlyList<(long ArticleId, float[] Vector, string Model)> batch,
            CancellationToken ct)
        {
            Saved.AddRange(batch);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeProvider(int dim) : IEmbeddingProvider
    {
        public string ModelId => "fake-model";
        public List<string> CapturedTexts { get; } = [];

        public Task<float[]> EmbedAsync(string text, CancellationToken ct) =>
            Task.FromResult(new float[dim]);

        public Task<IReadOnlyList<float[]>> EmbedBatchAsync(
            IReadOnlyList<string> texts, CancellationToken ct)
        {
            CapturedTexts.AddRange(texts);
            return Task.FromResult<IReadOnlyList<float[]>>(
                texts.Select(_ => new float[dim]).ToList());
        }
    }
}
