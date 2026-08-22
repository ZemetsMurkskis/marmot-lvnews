using Microsoft.EntityFrameworkCore;
using Npgsql;
using Pipeline.Cli;
using Pipeline.Data;
using Pipeline.Ingest.Http;
using Pipeline.Ingest.Rss;
using Pipeline.Ingest.Telegram;

namespace Pipeline.Ingest;

/// <summary>
/// Phase 1: fetch new articles from the sources.yaml allowlist (RSS + Telegram).
/// Only sources with a non-null checked_date are ingested.
/// </summary>
public sealed class IngestCommand : IPipelineCommand
{
    private readonly SourceLoader _sourceLoader;
    private readonly RssIngester _rssIngester;
    private readonly ArticleExtractor _extractor;
    private readonly TelegramIngester _telegramIngester;
    private readonly ArticleRepository _articleRepo;

    public IngestCommand(
        SourceLoader sourceLoader,
        RssIngester rssIngester,
        ArticleExtractor extractor,
        TelegramIngester telegramIngester,
        ArticleRepository articleRepo)
    {
        _sourceLoader = sourceLoader;
        _rssIngester = rssIngester;
        _extractor = extractor;
        _telegramIngester = telegramIngester;
        _articleRepo = articleRepo;
    }

    // Parameterless ctor for dry-run stub (used in check.sh and CommandRouterTests)
    public IngestCommand() : this(
        new SourceLoader(FindSourcesYaml(), Serilog.Log.Logger),
        null!, null!, null!, null!)
    {
    }

    public string Name => "ingest";
    public string Description => "Fetch new articles from the sources.yaml allowlist.";

    public async Task<int> ExecuteAsync(CommandContext context, CancellationToken cancellationToken)
    {
        if (context.DryRun)
        {
            var all = _sourceLoader.Load();
            var cleared = all.Where(s => s.IsCleared).ToList();
            context.Logger.Information(
                "ingest --dry-run: {Total} sources in YAML, {Cleared} cleared. No I/O performed.",
                all.Count, cleared.Count);
            return ExitCodes.Success;
        }

        if (_articleRepo == null)
        {
            context.Logger.Error(
                "ingest: no repository configured. Run with --dry-run or ensure DB is reachable.");
            return ExitCodes.Error;
        }

        var sources = _sourceLoader.LoadCleared();
        if (sources.Count == 0)
        {
            context.Logger.Warning(
                "ingest: no sources are cleared for ingest (all checked_date values are null). " +
                "Set checked_date in sources.yaml after the sanctions/NEPLP check.");
            return ExitCodes.Success;
        }

        // Sync source rows first so we have IDs.
        var sourceIds = await _articleRepo.SyncSourcesAsync(sources, cancellationToken);
        context.Logger.Information("Synced {Count} source rows to DB", sourceIds.Count);

        int rssNew = 0, rssSeen = 0;
        int tgNew = 0, tgSeen = 0;

        // RSS ingest
        foreach (var src in sources.Where(s => s.SourceType == "rss"))
        {
            if (!sourceIds.TryGetValue(src.Key, out var sourceId)) continue;

            await foreach (var article in _rssIngester.IngestAsync(src, cancellationToken))
            {
                // Fetch full text (internal-only — never logged).
                var (fullText, extractedLede) = await _extractor.ExtractAsync(
                    article.Url, src.CrawlDelaySeconds, cancellationToken);

                var enriched = article with
                {
                    FullText = fullText,
                    Lede = article.Lede ?? extractedLede
                };

                if (await _articleRepo.UpsertArticleAsync(enriched, sourceId, cancellationToken))
                    rssNew++;
                else
                    rssSeen++;
            }

            context.Logger.Information("RSS {Key}: +{New} new, {Seen} already seen", src.Key, rssNew, rssSeen);
        }

        // Telegram ingest (last 24 h by default)
        var since = DateTimeOffset.UtcNow.AddHours(-24);
        foreach (var src in sources.Where(s => s.SourceType == "telegram"))
        {
            if (!sourceIds.TryGetValue(src.Key, out var sourceId)) continue;

            await foreach (var article in _telegramIngester.IngestAsync(src, since, cancellationToken))
            {
                if (await _articleRepo.UpsertArticleAsync(article, sourceId, cancellationToken))
                    tgNew++;
                else
                    tgSeen++;
            }
        }

        context.Logger.Information(
            "ingest complete: RSS +{RssNew} new ({RssSeen} seen); Telegram +{TgNew} new ({TgSeen} seen)",
            rssNew, rssSeen, tgNew, tgSeen);

        return ExitCodes.Success;
    }

    private static string FindSourcesYaml()
    {
        // Walk up from the binary location to find sources.yaml at repo root.
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "sources.yaml");
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        return "sources.yaml";
    }
}
