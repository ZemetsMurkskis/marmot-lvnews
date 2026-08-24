using System.Globalization;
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
public sealed class ArticleRepository : IArticleEmbeddingStore, IClusterStore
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

    public async Task<IReadOnlyList<ArticleForEmbedding>> GetArticlesWithoutEmbeddingsAsync(
        int limit, CancellationToken ct)
    {
        await using var db = new AppDbContext(_options);
        await using var conn = (NpgsqlConnection)db.Database.GetDbConnection();
        await conn.OpenAsync(ct);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
SELECT a.id, a.title, a.lede
FROM articles a
LEFT JOIN article_embeddings ae ON ae.article_id = a.id
WHERE ae.article_id IS NULL
ORDER BY a.id
LIMIT @limit";
        cmd.Parameters.AddWithValue("limit", limit);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var results = new List<ArticleForEmbedding>();
        while (await reader.ReadAsync(ct))
        {
            results.Add(new ArticleForEmbedding(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2)));
        }
        return results;
    }

    public async Task<int> CountArticlesWithEmbeddingsAsync(CancellationToken ct)
    {
        await using var db = new AppDbContext(_options);
        await using var conn = (NpgsqlConnection)db.Database.GetDbConnection();
        await conn.OpenAsync(ct);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM article_embeddings";
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }

    public async Task<int> CountArticlesWithoutEmbeddingsAsync(CancellationToken ct)
    {
        await using var db = new AppDbContext(_options);
        await using var conn = (NpgsqlConnection)db.Database.GetDbConnection();
        await conn.OpenAsync(ct);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
SELECT COUNT(*)
FROM articles a
LEFT JOIN article_embeddings ae ON ae.article_id = a.id
WHERE ae.article_id IS NULL";
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }

    public async Task SaveEmbeddingBatchAsync(
        IReadOnlyList<(long ArticleId, float[] Vector, string Model)> batch,
        CancellationToken ct)
    {
        if (batch.Count == 0) return;

        await using var db = new AppDbContext(_options);
        await using var conn = (NpgsqlConnection)db.Database.GetDbConnection();
        await conn.OpenAsync(ct);

        foreach (var (articleId, vector, model) in batch)
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
INSERT INTO article_embeddings (article_id, embedding, model, created_at)
VALUES (@article_id, @embedding::vector(1024), @model, NOW())
ON CONFLICT (article_id) DO NOTHING";

            cmd.Parameters.AddWithValue("article_id", articleId);
            cmd.Parameters.AddWithValue("embedding",
                "[" + string.Join(",",
                    vector.Select(v => v.ToString("R", CultureInfo.InvariantCulture))) + "]");
            cmd.Parameters.AddWithValue("model", model);

            await cmd.ExecuteNonQueryAsync(ct);
        }
    }

    public async Task<IReadOnlyList<ArticleForClustering>> GetUnclusteredArticlesAsync(
        CancellationToken ct)
    {
        await using var db = new AppDbContext(_options);
        await using var conn = (NpgsqlConnection)db.Database.GetDbConnection();
        await conn.OpenAsync(ct);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
SELECT a.id, a.title, a.lede, s.source_type,
       COALESCE(a.published_at, a.fetched_at) AS article_time
FROM articles a
JOIN sources s ON s.id = a.source_id
JOIN article_embeddings ae ON ae.article_id = a.id
LEFT JOIN cluster_members cm ON cm.article_id = a.id
WHERE cm.article_id IS NULL
ORDER BY article_time";

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var results = new List<ArticleForClustering>();
        while (await reader.ReadAsync(ct))
        {
            results.Add(new ArticleForClustering(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.GetString(3),
                new DateTimeOffset(
                    DateTime.SpecifyKind(reader.GetDateTime(4), DateTimeKind.Utc))));
        }
        return results;
    }

    /// <summary>
    /// Vector kNN via pgvector's <c>&lt;=&gt;</c> (cosine distance) — raw SQL per
    /// CLAUDE.md; the HNSW index on article_embeddings serves this query.
    /// </summary>
    public async Task<ClusterNeighbor?> GetNearestClusteredNeighborAsync(
        long articleId, DateTimeOffset articleTime, int windowHours, CancellationToken ct)
    {
        await using var db = new AppDbContext(_options);
        await using var conn = (NpgsqlConnection)db.Database.GetDbConnection();
        await conn.OpenAsync(ct);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
SELECT a.id, cm.cluster_id,
       ae.embedding <=> (SELECT embedding FROM article_embeddings WHERE article_id = @article_id)
           AS distance,
       a.title, a.lede
FROM article_embeddings ae
JOIN articles a ON a.id = ae.article_id
JOIN cluster_members cm ON cm.article_id = a.id
WHERE COALESCE(a.published_at, a.fetched_at) BETWEEN @window_from AND @window_to
ORDER BY distance
LIMIT 1";

        cmd.Parameters.AddWithValue("article_id", articleId);
        cmd.Parameters.AddWithValue("window_from",
            articleTime.UtcDateTime.AddHours(-windowHours));
        cmd.Parameters.AddWithValue("window_to",
            articleTime.UtcDateTime.AddHours(windowHours));

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            return null;

        return new ClusterNeighbor(
            reader.GetInt64(0),
            reader.GetInt32(1),
            reader.GetDouble(2),
            reader.GetString(3),
            reader.IsDBNull(4) ? null : reader.GetString(4));
    }

    public async Task<int> CreateClusterAsync(long articleId, CancellationToken ct)
    {
        await using var db = new AppDbContext(_options);
        await using var conn = (NpgsqlConnection)db.Database.GetDbConnection();
        await conn.OpenAsync(ct);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
WITH new_cluster AS (
    INSERT INTO clusters (created_at, updated_at)
    VALUES (NOW(), NOW())
    RETURNING id
)
INSERT INTO cluster_members (cluster_id, article_id, added_at)
SELECT id, @article_id, NOW() FROM new_cluster
RETURNING cluster_id";

        cmd.Parameters.AddWithValue("article_id", articleId);
        return (int)(await cmd.ExecuteScalarAsync(ct))!;
    }

    public async Task AddToClusterAsync(int clusterId, long articleId, CancellationToken ct)
    {
        await using var db = new AppDbContext(_options);
        await using var conn = (NpgsqlConnection)db.Database.GetDbConnection();
        await conn.OpenAsync(ct);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
INSERT INTO cluster_members (cluster_id, article_id, added_at)
VALUES (@cluster_id, @article_id, NOW())
ON CONFLICT (cluster_id, article_id) DO NOTHING;
UPDATE clusters SET updated_at = NOW() WHERE id = @cluster_id";

        cmd.Parameters.AddWithValue("cluster_id", clusterId);
        cmd.Parameters.AddWithValue("article_id", articleId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// For each clustered article, a LATERAL kNN finds its single nearest article in a
    /// DIFFERENT cluster within ±windowHours (pgvector <c>&lt;=&gt;</c>, served by the HNSW
    /// index — not naive pairwise). Rows are collapsed to one per unordered cluster pair,
    /// keeping the minimum-distance article pair (single linkage). Only pairs within
    /// maxDistance survive.
    /// </summary>
    public async Task<IReadOnlyList<ClusterMergeCandidate>> GetClusterMergeCandidatesAsync(
        int windowHours, double maxDistance, CancellationToken ct)
    {
        await using var db = new AppDbContext(_options);
        await using var conn = (NpgsqlConnection)db.Database.GetDbConnection();
        await conn.OpenAsync(ct);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
SELECT DISTINCT ON (LEAST(cm.cluster_id, nbr.cluster_id), GREATEST(cm.cluster_id, nbr.cluster_id))
       LEAST(cm.cluster_id, nbr.cluster_id)    AS cluster_a,
       GREATEST(cm.cluster_id, nbr.cluster_id) AS cluster_b,
       nbr.distance,
       CASE WHEN cm.cluster_id < nbr.cluster_id THEN a.title    ELSE nbr.title END AS title_a,
       CASE WHEN cm.cluster_id < nbr.cluster_id THEN a.lede     ELSE nbr.lede  END AS lede_a,
       CASE WHEN cm.cluster_id < nbr.cluster_id THEN nbr.title  ELSE a.title   END AS title_b,
       CASE WHEN cm.cluster_id < nbr.cluster_id THEN nbr.lede   ELSE a.lede    END AS lede_b
FROM cluster_members cm
JOIN articles a           ON a.id = cm.article_id
JOIN article_embeddings ae ON ae.article_id = a.id
JOIN LATERAL (
    SELECT cm2.cluster_id, ae2.embedding <=> ae.embedding AS distance, a2.title, a2.lede
    FROM article_embeddings ae2
    JOIN articles a2           ON a2.id = ae2.article_id
    JOIN cluster_members cm2   ON cm2.article_id = a2.id
    WHERE cm2.cluster_id <> cm.cluster_id
      AND COALESCE(a2.published_at, a2.fetched_at)
          BETWEEN COALESCE(a.published_at, a.fetched_at) - make_interval(hours => @window)
              AND COALESCE(a.published_at, a.fetched_at) + make_interval(hours => @window)
    ORDER BY ae2.embedding <=> ae.embedding
    LIMIT 1
) nbr ON true
WHERE nbr.distance <= @max_distance
ORDER BY LEAST(cm.cluster_id, nbr.cluster_id), GREATEST(cm.cluster_id, nbr.cluster_id), nbr.distance";

        cmd.Parameters.AddWithValue("window", windowHours);
        cmd.Parameters.AddWithValue("max_distance", maxDistance);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var results = new List<ClusterMergeCandidate>();
        while (await reader.ReadAsync(ct))
        {
            results.Add(new ClusterMergeCandidate(
                reader.GetInt32(0),
                reader.GetInt32(1),
                reader.GetDouble(2),
                reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.GetString(5),
                reader.IsDBNull(6) ? null : reader.GetString(6)));
        }
        // DISTINCT ON orders by cluster pair; re-sort by distance for greedy ascending merge.
        return results.OrderBy(c => c.Distance).ToList();
    }

    public async Task MergeClustersAsync(int targetClusterId, int sourceClusterId, CancellationToken ct)
    {
        if (targetClusterId == sourceClusterId) return;

        await using var db = new AppDbContext(_options);
        await using var conn = (NpgsqlConnection)db.Database.GetDbConnection();
        await conn.OpenAsync(ct);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
UPDATE cluster_members SET cluster_id = @target
WHERE cluster_id = @source
  AND article_id NOT IN (SELECT article_id FROM cluster_members WHERE cluster_id = @target);
DELETE FROM cluster_members WHERE cluster_id = @source;
DELETE FROM clusters WHERE id = @source;
UPDATE clusters SET updated_at = NOW() WHERE id = @target";

        cmd.Parameters.AddWithValue("target", targetClusterId);
        cmd.Parameters.AddWithValue("source", sourceClusterId);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
