using System.Text.RegularExpressions;
using Pipeline.Data;

namespace Pipeline.Clustering;

/// <summary>
/// Conservative pre-filter: excludes Telegram posts that carry no clusterable text —
/// empty, URL-only (e.g. a bare Instagram link), or below a minimum length of actual
/// text once URLs are stripped. Digests and promos are NOT filtered yet. RSS articles
/// are never filtered.
/// </summary>
public static partial class TelegramPreFilter
{
    [GeneratedRegex(@"https?://\S+|www\.\S+", RegexOptions.IgnoreCase)]
    private static partial Regex UrlPattern();

    /// <summary>True if the article should be excluded from clustering.</summary>
    public static bool ShouldExclude(ArticleForClustering article, ClusteringOptions options)
    {
        if (article.SourceType != "telegram")
            return false;

        var text = $"{article.Title} {article.Lede ?? ""}";
        var withoutUrls = UrlPattern().Replace(text, " ");
        var actualChars = withoutUrls.Count(c => !char.IsWhiteSpace(c));

        return actualChars < options.MinTelegramTextChars;
    }
}
