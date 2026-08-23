using Pipeline.Cli;
using Pipeline.Data;

namespace Pipeline.Embeddings;

public sealed class EmbedCommand : IPipelineCommand
{
    private const int BatchSize = 32;

    public string Name => "embed";
    public string Description => "Generate and store embeddings for articles that lack them.";

    private readonly IEmbeddingProvider _provider;
    private readonly IArticleEmbeddingStore _store;

    public EmbedCommand(IEmbeddingProvider provider, IArticleEmbeddingStore store)
    {
        _provider = provider;
        _store = store;
    }

    public async Task<int> ExecuteAsync(CommandContext context, CancellationToken ct)
    {
        var logger = context.Logger;

        if (context.DryRun)
        {
            logger.Information("embed --dry-run: would embed articles that lack vectors. No I/O performed.");
            return ExitCodes.Success;
        }

        var alreadyEmbedded = await _store.CountArticlesWithEmbeddingsAsync(ct);
        var totalEmbedded = 0;

        while (true)
        {
            var articles = await _store.GetArticlesWithoutEmbeddingsAsync(BatchSize, ct);
            if (articles.Count == 0) break;

            var texts = articles.Select(BuildText).ToList();
            var vectors = await _provider.EmbedBatchAsync(texts, ct);

            var batch = articles
                .Select((a, i) => (a.Id, vectors[i], _provider.ModelId))
                .ToList();

            await _store.SaveEmbeddingBatchAsync(batch, ct);
            totalEmbedded += articles.Count;
        }

        logger.Information(
            "embed: {Embedded} embedded this run, {Skipped} already had embeddings.",
            totalEmbedded, alreadyEmbedded);

        return ExitCodes.Success;
    }

    public static string BuildText(ArticleForEmbedding article) =>
        string.IsNullOrEmpty(article.Lede)
            ? article.Title
            : $"{article.Title} {article.Lede}";
}
