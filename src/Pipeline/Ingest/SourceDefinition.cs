using YamlDotNet.Serialization;

namespace Pipeline.Ingest;

public sealed class SourceDefinition
{
    [YamlMember(Alias = "key")]
    public string Key { get; set; } = null!;

    [YamlMember(Alias = "name")]
    public string Name { get; set; } = null!;

    [YamlMember(Alias = "homepage")]
    public string Homepage { get; set; } = null!;

    [YamlMember(Alias = "lang")]
    public string Lang { get; set; } = null!;

    [YamlMember(Alias = "source_type")]
    public string SourceType { get; set; } = null!;

    [YamlMember(Alias = "rss_url")]
    public string? RssUrl { get; set; }

    [YamlMember(Alias = "channel")]
    public string? Channel { get; set; }

    [YamlMember(Alias = "crawl_delay_seconds")]
    public int? CrawlDelaySeconds { get; set; }

    [YamlMember(Alias = "checked_date")]
    public string? CheckedDate { get; set; }

    [YamlMember(Alias = "category")]
    public string? Category { get; set; }

    [YamlMember(Alias = "ingest")]
    public bool Ingest { get; set; } = true;

    [YamlMember(Alias = "exclude_reason")]
    public string? ExcludeReason { get; set; }

    [YamlMember(Alias = "notes")]
    public string? Notes { get; set; }

    public bool IsCleared => CheckedDate != null;
}

internal sealed class SourcesYamlRoot
{
    [YamlMember(Alias = "sources")]
    public List<SourceDefinition> Sources { get; set; } = new();
}
