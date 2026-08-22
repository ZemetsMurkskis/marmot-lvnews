using Serilog;

namespace Pipeline.Ingest.Http;

/// <summary>
/// Minimal robots.txt parser. Checks whether our User-Agent is allowed to fetch a URL.
/// Honors Disallow directives for "lvnews-ingest" and the wildcard "*" agent.
/// CLAUDE.md: "Honor robots.txt and TDM opt-outs in every fetcher."
/// </summary>
public sealed class RobotsChecker
{
    private const string OurAgent = "lvnews-ingest";
    private readonly System.Net.Http.HttpClient _http;
    private readonly ILogger _logger;
    private readonly Dictionary<string, RobotsRules> _cache = new(StringComparer.OrdinalIgnoreCase);

    public RobotsChecker(System.Net.Http.HttpClient http, ILogger logger)
    {
        _http = http;
        _logger = logger;
    }

    public async Task<bool> IsAllowedAsync(string url, CancellationToken ct)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return true;

        var origin = $"{uri.Scheme}://{uri.Host}";
        if (!_cache.TryGetValue(origin, out var rules))
        {
            rules = await FetchRulesAsync(origin, ct);
            _cache[origin] = rules;
        }

        return rules.IsAllowed(uri.PathAndQuery);
    }

    private async Task<RobotsRules> FetchRulesAsync(string origin, CancellationToken ct)
    {
        var robotsUrl = $"{origin}/robots.txt";
        try
        {
            var text = await _http.GetStringAsync(robotsUrl, ct);
            return RobotsRules.Parse(text, OurAgent);
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "Could not fetch robots.txt for {Origin}; treating as allow-all", origin);
            return RobotsRules.AllowAll;
        }
    }
}

internal sealed class RobotsRules
{
    public static readonly RobotsRules AllowAll = new([]);

    private readonly List<string> _disallowedPrefixes;

    private RobotsRules(List<string> disallowedPrefixes)
    {
        _disallowedPrefixes = disallowedPrefixes;
    }

    public bool IsAllowed(string path)
    {
        foreach (var prefix in _disallowedPrefixes)
        {
            if (prefix.Length > 0 && path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return false;
        }
        return true;
    }

    public static RobotsRules Parse(string text, string ourAgent)
    {
        var disallowed = new List<string>();
        bool inOurBlock = false;
        bool inWildcard = false;
        var ourBlockDisallowed = new List<string>();
        var wildcardDisallowed = new List<string>();

        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.StartsWith('#')) continue;

            var colonIdx = line.IndexOf(':');
            if (colonIdx < 0) continue;

            var field = line[..colonIdx].Trim().ToLowerInvariant();
            var value = line[(colonIdx + 1)..].Trim();

            switch (field)
            {
                case "user-agent":
                    inOurBlock = value.Equals(ourAgent, StringComparison.OrdinalIgnoreCase);
                    inWildcard = value == "*";
                    break;
                case "disallow":
                    if (inOurBlock) ourBlockDisallowed.Add(value);
                    else if (inWildcard) wildcardDisallowed.Add(value);
                    break;
            }
        }

        // Our specific agent rules take precedence; fall back to wildcard.
        disallowed.AddRange(ourBlockDisallowed.Count > 0 ? ourBlockDisallowed : wildcardDisallowed);
        return new RobotsRules(disallowed);
    }
}
