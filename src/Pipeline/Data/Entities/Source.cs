namespace Pipeline.Data.Entities;

/// <summary>
/// A curated ingestion source, mirroring one entry in <c>sources.yaml</c>.
/// A source is only ingestible once <see cref="CheckedDate"/> is set (sanctions/NEPLP
/// clearance) — enforced by the ingest pipeline, not the schema.
/// </summary>
public class Source
{
    public int Id { get; set; }

    /// <summary>Stable slug, unique. Matches the <c>key</c> in sources.yaml.</summary>
    public string Key { get; set; } = null!;

    public string Name { get; set; } = null!;

    public string Homepage { get; set; } = null!;

    /// <summary>Primary language of the source: <c>lv</c> or <c>ru</c>.</summary>
    public string Lang { get; set; } = null!;

    /// <summary><c>rss</c> or <c>telegram</c>.</summary>
    public string SourceType { get; set; } = null!;

    /// <summary>RSS feed URL (source_type = rss). Null for Telegram sources.</summary>
    public string? RssFeedUrl { get; set; }

    /// <summary>Telegram channel handle without @ (source_type = telegram). Null for RSS sources.</summary>
    public string? TelegramChannel { get; set; }

    /// <summary>Minimum seconds between fetches, from robots.txt. Null means no enforced delay.</summary>
    public int? CrawlDelaySeconds { get; set; }

    /// <summary>
    /// Date the source was checked against the EU sanctions list and NEPLP blocklist.
    /// <c>null</c> means not yet cleared — the source must not be fetched.
    /// </summary>
    public DateOnly? CheckedDate { get; set; }

    public ICollection<Article> Articles { get; set; } = new List<Article>();
}
