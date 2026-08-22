namespace Pipeline.Ingest;

public sealed record ArticleDto(
    string Url,
    string Title,
    string? Lede,
    string? FullText,
    string? Lang,
    DateTimeOffset? PublishedAt,
    DateTimeOffset FetchedAt
);
