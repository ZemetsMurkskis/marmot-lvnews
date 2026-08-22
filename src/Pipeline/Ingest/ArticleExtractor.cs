using AngleSharp;
using AngleSharp.Html.Parser;
using Pipeline.Ingest.Http;
using Serilog;
using SmartReader;

namespace Pipeline.Ingest;

/// <summary>
/// Fetches full article text from a URL.
/// Primary: SmartReader (Readability algorithm).
/// Fallback: AngleSharp CSS-selector extraction (article/main body text).
/// Result FullText is INTERNAL-ONLY per CLAUDE.md — never exposed outside the data layer.
/// </summary>
public sealed class ArticleExtractor
{
    private readonly HttpFetcher _fetcher;
    private readonly ILogger _logger;

    public ArticleExtractor(HttpFetcher fetcher, ILogger logger)
    {
        _fetcher = fetcher;
        _logger = logger;
    }

    /// <summary>
    /// Returns (fullText, lede). fullText is internal-only. lede is ≤ 200 chars.
    /// </summary>
    public async Task<(string? FullText, string? Lede)> ExtractAsync(
        string url, int? crawlDelaySeconds, CancellationToken ct)
    {
        string html;
        try
        {
            html = await _fetcher.FetchStringAsync(url, crawlDelaySeconds, ct);
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "ArticleExtractor: fetch failed for {Url}", url);
            return (null, null);
        }

        // Try SmartReader first.
        try
        {
            var reader = new Reader(url, html);
            var article = await reader.GetArticleAsync();
            if (article?.IsReadable == true && !string.IsNullOrWhiteSpace(article.TextContent))
            {
                var fullText = article.TextContent.Trim();
                var lede = Truncate(fullText, 200);
                return (fullText, lede);
            }
        }
        catch (Exception ex)
        {
            _logger.Debug(ex, "SmartReader failed for {Url}; trying AngleSharp fallback", url);
        }

        // AngleSharp fallback: grab text from article/main/[role=main], then body.
        try
        {
            var parser = new HtmlParser();
            using var document = await parser.ParseDocumentAsync(html, ct);

            var candidates = new[] { "article", "main", "[role=main]", ".article-body", ".post-content", "body" };
            foreach (var selector in candidates)
            {
                var el = document.QuerySelector(selector);
                if (el == null) continue;
                var text = el.TextContent.Trim();
                if (text.Length < 100) continue;
                var lede = Truncate(text, 200);
                return (text, lede);
            }
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "AngleSharp fallback failed for {Url}", url);
        }

        return (null, null);
    }

    private static string Truncate(string text, int max)
    {
        if (text.Length <= max) return text;
        var cut = text.LastIndexOf(' ', max);
        return cut > 0 ? text[..cut] : text[..max];
    }
}
