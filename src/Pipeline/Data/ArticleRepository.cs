using Microsoft.EntityFrameworkCore;
using Npgsql;
using Pipeline.Ingest;
using Serilog;

namespace Pipeline.Data;

/// <summary>
/// All article and source persistence. Raw SQL via EF's ExecuteSqlRaw/SqlQuery —
/// per CLAUDE.md: "The article upsert (ON CONFLICT) and vector kNN queries are raw SQL…
/// never emulate them in LINQ, never add bulk/upsert packages."
/// </summary>
public sealed class ArticleRepository
{
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly ILogger _logger;

    public ArticleRepository(DbContextOptions<AppDbContext> options, ILogger logger)
    {
        _options = options;
        _logger = logger;
    }

    /// <summary>
    /// Upserts all cleared sources from YAML into the DB. Returns a key→id map.
    /// </summary>
    public async Task<Dictionary<string, int>> SyncSourcesAsync(
        IEnumerable<SourceDefinition> sources, CancellationToken ct)
    {
        await using var db = new AppDbContext(_options);
        await using var conn = (NpgsqlConnection)db.Database.GetDbConnection();
        await conn.OpenAsync(ct);

        var result = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var s in sources)
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
INSERT INTO sources (key, name, homepage, lang, source_type, rss_feed_url, telegram_channel,
                     crawl_delay_seconds, checked_date)
VALUES (@key, @name, @homepage, @lang, @source_type, @rss_feed_url, @telegram_channel,
        @crawl_delay_seconds, @checked_date)
ON CONFLICT (key) DO UPDATE SET
    name               = EXCLUDED.name,
    homepage           = EXCLUDED.homepage,
    lang               = EXCLUDED.lang,
    source_type        = EXCLUDED.source_type,
    rss_feed_url       = EXCLUDED.rss_feed_url,
    telegram_channel   = EXCLUDED.telegram_channel,
    crawl_delay_seconds = EXCLUDED.crawl_delay_seconds,
    checked_date       = EXCLUDED.checked_date
RETURNING id";

            cmd.Parameters.AddWithValue("key", s.Key);
            cmd.Parameters.AddWithValue("name", s.Name);
            cmd.Parameters.AddWithValue("homepage", s.Homepage);
            cmd.Parameters.AddWithValue("lang", s.Lang);
            cmd.Parameters.AddWithValue("source_type", s.SourceType);
            cmd.Parameters.AddWithValue("rss_feed_url", (object?)s.RssUrl ?? DBNull.Value);
            cmd.Parameters.AddWithValue("telegram_channel", (object?)s.Channel ?? DBNull.Value);
            cmd.Parameters.AddWithValue("crawl_delay_seconds", (object?)s.CrawlDelaySeconds ?? DBNull.Value);

            DateOnly? checkedDate = null;
            if (s.CheckedDate != null && DateOnly.TryParse(s.CheckedDate, out var d))
                checkedDate = d;
            cmd.Parameters.AddWithValue("checked_date", (object?)checkedDate ?? DBNull.Value);

            var id = (int)(await cmd.ExecuteScalarAsync(ct))!;
            result[s.Key] = id;
        }

        return result;
    }

    /// <summary>
    /// Inserts an article; silently ignores duplicates (ON CONFLICT DO NOTHING on url).
    /// Returns true if a new row was inserted.
    /// NOTE: full_text is stored but never logged (CLAUDE.md invariant).
    /// </summary>
    public async Task<bool> UpsertArticleAsync(
        ArticleDto article, int sourceId, CancellationToken ct)
    {
        await using var db = new AppDbContext(_options);
        await using var conn = (NpgsqlConnection)db.Database.GetDbConnection();
        await conn.OpenAsync(ct);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
INSERT INTO articles (source_id, url, title, lede, full_text, lang, published_at, fetched_at)
VALUES (@source_id, @url, @title, @lede, @full_text, @lang, @published_at, @fetched_at)
ON CONFLICT (url) DO NOTHING
RETURNING id";

        cmd.Parameters.AddWithValue("source_id", sourceId);
        cmd.Parameters.AddWithValue("url", article.Url);
        cmd.Parameters.AddWithValue("title", article.Title);
        cmd.Parameters.AddWithValue("lede", (object?)article.Lede ?? DBNull.Value);
        cmd.Parameters.AddWithValue("full_text", (object?)article.FullText ?? DBNull.Value);
        cmd.Parameters.AddWithValue("lang", (object?)article.Lang ?? DBNull.Value);
        cmd.Parameters.AddWithValue("published_at",
            (object?)(article.PublishedAt.HasValue
                ? (DateTime?)article.PublishedAt.Value.UtcDateTime
                : null) ?? DBNull.Value);
        cmd.Parameters.AddWithValue("fetched_at", article.FetchedAt.UtcDateTime);

        var scalar = await cmd.ExecuteScalarAsync(ct);
        return scalar is not null and not DBNull;
    }
}
