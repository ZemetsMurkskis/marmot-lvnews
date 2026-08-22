using Serilog;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace Pipeline.Ingest;

public sealed class SourceLoader
{
    private readonly string _yamlPath;
    private readonly ILogger _logger;

    public SourceLoader(string yamlPath, ILogger logger)
    {
        _yamlPath = yamlPath;
        _logger = logger;
    }

    public IReadOnlyList<SourceDefinition> Load()
    {
        var yaml = File.ReadAllText(_yamlPath);

        var deserializer = new DeserializerBuilder()
            .WithNamingConvention(UnderscoredNamingConvention.Instance)
            .IgnoreUnmatchedProperties()
            .Build();

        var root = deserializer.Deserialize<SourcesYamlRoot>(yaml);

        var all = root.Sources;
        var cleared = all.Where(s => s.IsCleared).ToList();

        _logger.Debug(
            "SourceLoader: {Total} sources in YAML, {Cleared} cleared for ingest",
            all.Count, cleared.Count);

        return all;
    }

    /// <summary>
    /// Returns sources eligible for fetching: ingest == true AND checked_date is set AND has a feed URL/channel.
    /// Both gates are required — ingest:false or checked_date:null means skip.
    /// </summary>
    public IReadOnlyList<SourceDefinition> LoadCleared()
    {
        return Load()
            .Where(s => s.Ingest)
            .Where(s => s.IsCleared)
            .Where(s =>
                (s.SourceType == "rss" && s.RssUrl != null) ||
                (s.SourceType == "telegram" && s.Channel != null))
            .ToList();
    }
}
