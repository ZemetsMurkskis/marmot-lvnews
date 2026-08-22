using System.Runtime.CompilerServices;
using System.Xml;
using System.Xml.Linq;
using Pipeline.Ingest.Http;
using Serilog;

namespace Pipeline.Ingest.Rss;

/// <summary>
/// Fetches and parses an RSS 2.0 or Atom feed for a single source.
/// Primary: XDocument parse. Fallback: forward-only XmlReader for malformed feeds.
/// </summary>
public sealed class RssIngester
{
    private static readonly XNamespace Atom = "http://www.w3.org/2005/Atom";
    private static readonly XNamespace Content = "http://purl.org/rss/1.0/modules/content/";
    private static readonly XNamespace DcNs = "http://purl.org/dc/elements/1.1/";

    private readonly HttpFetcher _fetcher;
    private readonly ILogger _logger;

    public RssIngester(HttpFetcher fetcher, ILogger logger)
    {
        _fetcher = fetcher;
        _logger = logger;
    }

    public async IAsyncEnumerable<ArticleDto> IngestAsync(
        SourceDefinition source,
        [EnumeratorCancellation] CancellationToken ct)
    {
        var feedUrl = source.RssUrl!;
        Stream stream;
        try
        {
            stream = await _fetcher.FetchStreamAsync(feedUrl, source.CrawlDelaySeconds, ct);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "RSS fetch failed for {Key} ({Url})", source.Key, feedUrl);
            yield break;
        }

        await using (stream)
        {
            List<ArticleDto> articles;
            try
            {
                var doc = await XDocument.LoadAsync(stream, LoadOptions.None, ct);
                articles = ParseDocument(doc, source, feedUrl);
            }
            catch (XmlException xmlEx)
            {
                _logger.Warning(xmlEx, "XDocument failed for {Key}; trying XmlReader fallback", source.Key);
                stream.Seek(0, SeekOrigin.Begin);
                articles = ParseWithXmlReader(stream, source, feedUrl);
            }

            foreach (var a in articles)
                yield return a;
        }
    }

    private List<ArticleDto> ParseDocument(XDocument doc, SourceDefinition source, string feedUrl)
    {
        var root = doc.Root;
        if (root == null) return [];

        var fetched = DateTimeOffset.UtcNow;

        // RSS 2.0
        if (root.Name.LocalName == "rss")
        {
            return root
                .Element("channel")?
                .Elements("item")
                .Select(item => ParseRssItem(item, source.Lang, fetched))
                .OfType<ArticleDto>()
                .ToList() ?? [];
        }

        // Atom
        if (root.Name == Atom + "feed" || root.Name.LocalName == "feed")
        {
            return root
                .Elements(Atom + "entry")
                .Select(entry => ParseAtomEntry(entry, source.Lang, fetched))
                .OfType<ArticleDto>()
                .ToList();
        }

        _logger.Warning("Unrecognised feed format at {Url}", feedUrl);
        return [];
    }

    private static ArticleDto? ParseRssItem(XElement item, string sourceLang, DateTimeOffset fetched)
    {
        var link = item.Element("link")?.Value?.Trim()
                   ?? item.Element("guid")?.Value?.Trim();
        var title = item.Element("title")?.Value?.Trim();
        if (string.IsNullOrEmpty(link) || string.IsNullOrEmpty(title)) return null;

        var description = item.Element("description")?.Value
                          ?? item.Element(Content + "encoded")?.Value;
        var lede = ExtractLede(description);

        var pubDateStr = item.Element("pubDate")?.Value
                         ?? item.Element(DcNs + "date")?.Value;

        return new ArticleDto(link, title, lede, null, sourceLang, TryParseDate(pubDateStr), fetched);
    }

    private static ArticleDto? ParseAtomEntry(XElement entry, string sourceLang, DateTimeOffset fetched)
    {
        var link = entry.Elements(Atom + "link")
                        .FirstOrDefault(l => l.Attribute("rel")?.Value is null or "alternate")
                        ?.Attribute("href")?.Value?.Trim();
        if (string.IsNullOrEmpty(link)) return null;

        var title = entry.Element(Atom + "title")?.Value?.Trim();
        if (string.IsNullOrEmpty(title)) return null;

        var summary = entry.Element(Atom + "summary")?.Value
                      ?? entry.Element(Atom + "content")?.Value;
        var lede = ExtractLede(summary);

        var updatedStr = entry.Element(Atom + "updated")?.Value
                         ?? entry.Element(Atom + "published")?.Value;

        return new ArticleDto(link, title, lede, null, sourceLang, TryParseDate(updatedStr), fetched);
    }

    private List<ArticleDto> ParseWithXmlReader(Stream stream, SourceDefinition source, string feedUrl)
    {
        var results = new List<ArticleDto>();
        var fetched = DateTimeOffset.UtcNow;

        try
        {
            using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore });
            string? currentTitle = null, currentLink = null, currentDesc = null, currentPubDate = null;
            bool inItem = false;

            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element)
                {
                    switch (reader.LocalName.ToLowerInvariant())
                    {
                        case "item" or "entry": inItem = true; break;
                        case "title" when inItem: currentTitle = reader.ReadElementContentAsString(); break;
                        case "link" when inItem: currentLink = reader.ReadElementContentAsString(); break;
                        case "description" or "summary" when inItem: currentDesc = reader.ReadElementContentAsString(); break;
                        case "pubdate" or "updated" or "published" when inItem: currentPubDate = reader.ReadElementContentAsString(); break;
                    }
                }
                else if (reader.NodeType == XmlNodeType.EndElement
                    && reader.LocalName.ToLowerInvariant() is "item" or "entry")
                {
                    if (!string.IsNullOrEmpty(currentLink) && !string.IsNullOrEmpty(currentTitle))
                    {
                        results.Add(new ArticleDto(
                            currentLink.Trim(), currentTitle.Trim(),
                            ExtractLede(currentDesc), null,
                            source.Lang, TryParseDate(currentPubDate), fetched));
                    }
                    inItem = false;
                    currentTitle = currentLink = currentDesc = currentPubDate = null;
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "XmlReader fallback also failed for {Url}", feedUrl);
        }

        return results;
    }

    private static readonly string[] Rfc822DateTimeFormats =
    [
        "d MMM yyyy HH:mm:ss",
        "dd MMM yyyy HH:mm:ss",
    ];

    private static DateTimeOffset? TryParseDate(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;

        var ic = System.Globalization.CultureInfo.InvariantCulture;
        var ws = System.Globalization.DateTimeStyles.AllowWhiteSpaces;

        // ISO 8601 and standard formats — covers 80 % of feeds.
        if (DateTimeOffset.TryParse(raw, ic, ws, out var d1))
            return d1;

        var s = raw.Trim();

        // RFC 822 with numeric offset "+0000" or "-0700":
        //   "Thu, 14 Aug 2026 10:00:00 +0000" or "14 Aug 2026 10:00:00 -0500"
        var m = System.Text.RegularExpressions.Regex.Match(
            s, @"^(?:\w+,\s*)?(.+?)\s+([+-])(\d{2})(\d{2})\s*$");
        if (m.Success
            && DateTime.TryParseExact(m.Groups[1].Value.Trim(), Rfc822DateTimeFormats,
                ic, ws, out var dt))
        {
            var sign = m.Groups[2].Value == "+" ? 1 : -1;
            var off = new TimeSpan(sign * int.Parse(m.Groups[3].Value),
                                   sign * int.Parse(m.Groups[4].Value), 0);
            return new DateTimeOffset(dt, off);
        }

        // RFC 822 with textual zone "GMT"/"UT"/"UTC":
        var gm = System.Text.RegularExpressions.Regex.Match(
            s, @"^(?:\w+,\s*)?(.+?)\s+(?:GMT|UTC|UT)\s*$");
        if (gm.Success
            && DateTime.TryParseExact(gm.Groups[1].Value.Trim(), Rfc822DateTimeFormats,
                ic, ws, out var dt2))
            return new DateTimeOffset(dt2, TimeSpan.Zero);

        return null;
    }

    private static string? ExtractLede(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return null;
        // Strip HTML tags for the lede.
        var text = System.Text.RegularExpressions.Regex.Replace(html, "<[^>]+>", " ");
        text = System.Net.WebUtility.HtmlDecode(text);
        text = string.Join(' ', text.Split((char[])null!, StringSplitOptions.RemoveEmptyEntries));
        return text.Length > 200 ? text[..200] : text;
    }
}
