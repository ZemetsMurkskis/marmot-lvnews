using Polly;
using Polly.Retry;
using Serilog;

namespace Pipeline.Ingest.Http;

/// <summary>
/// Rate-limited, robot-respecting HTTP fetcher with Polly retry/backoff.
/// CLAUDE.md: "Honest User-Agent. Back off on 403/429 — never rotate agents or proxies."
/// </summary>
public sealed class HttpFetcher : IDisposable
{
    public const string UserAgent = "lvnews-ingest/1.0 (+https://github.com/ZemetsMurkskis/lvnews)";

    private readonly System.Net.Http.HttpClient _http;
    private readonly RobotsChecker _robots;
    private readonly ILogger _logger;
    private readonly ResiliencePipeline<System.Net.Http.HttpResponseMessage> _pipeline;

    // Per-domain last-fetch timestamp for crawl-delay enforcement.
    private readonly Dictionary<string, DateTimeOffset> _lastFetch = new(StringComparer.OrdinalIgnoreCase);

    public HttpFetcher(System.Net.Http.HttpClient http, RobotsChecker robots, ILogger logger)
    {
        _http = http;
        _robots = robots;
        _logger = logger;

        _pipeline = new ResiliencePipelineBuilder<System.Net.Http.HttpResponseMessage>()
            .AddRetry(new RetryStrategyOptions<System.Net.Http.HttpResponseMessage>
            {
                MaxRetryAttempts = 3,
                Delay = TimeSpan.FromSeconds(5),
                BackoffType = DelayBackoffType.Exponential,
                ShouldHandle = new PredicateBuilder<System.Net.Http.HttpResponseMessage>()
                    .HandleResult(r => r.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
                    .HandleResult(r => (int)r.StatusCode >= 500),
                OnRetry = args =>
                {
                    _logger.Warning(
                        "HTTP retry {Attempt} for {Url}: {Status}",
                        args.AttemptNumber + 1,
                        args.Outcome.Result?.RequestMessage?.RequestUri,
                        (int?)args.Outcome.Result?.StatusCode);
                    return ValueTask.CompletedTask;
                }
            })
            .Build();
    }

    public async Task<string> FetchStringAsync(string url, int? crawlDelaySeconds, CancellationToken ct)
    {
        await EnforceCrawlDelayAsync(url, crawlDelaySeconds, ct);

        if (!await _robots.IsAllowedAsync(url, ct))
        {
            _logger.Warning("robots.txt disallows {Url}; skipping", url);
            throw new InvalidOperationException($"robots.txt disallows {url}");
        }

        var response = await _pipeline.ExecuteAsync(
            async token =>
            {
                var r = await _http.GetAsync(url, token);
                if (r.StatusCode == System.Net.HttpStatusCode.Forbidden)
                {
                    _logger.Warning("403 Forbidden for {Url}; not retrying (CLAUDE.md)", url);
                    r.EnsureSuccessStatusCode();
                }
                return r;
            },
            ct);

        RecordFetch(url);
        return await response.Content.ReadAsStringAsync(ct);
    }

    public async Task<Stream> FetchStreamAsync(string url, int? crawlDelaySeconds, CancellationToken ct)
    {
        await EnforceCrawlDelayAsync(url, crawlDelaySeconds, ct);

        if (!await _robots.IsAllowedAsync(url, ct))
        {
            _logger.Warning("robots.txt disallows {Url}; skipping", url);
            throw new InvalidOperationException($"robots.txt disallows {url}");
        }

        var response = await _pipeline.ExecuteAsync(
            async token =>
            {
                var r = await _http.GetAsync(url, System.Net.Http.HttpCompletionOption.ResponseHeadersRead, token);
                if (r.StatusCode == System.Net.HttpStatusCode.Forbidden)
                {
                    _logger.Warning("403 Forbidden for {Url}; not retrying (CLAUDE.md)", url);
                    r.EnsureSuccessStatusCode();
                }
                return r;
            },
            ct);

        RecordFetch(url);
        return await response.Content.ReadAsStreamAsync(ct);
    }

    private async Task EnforceCrawlDelayAsync(string url, int? crawlDelaySeconds, CancellationToken ct)
    {
        if (crawlDelaySeconds is null or 0) return;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return;

        var domain = uri.Host;
        if (_lastFetch.TryGetValue(domain, out var last))
        {
            var elapsed = DateTimeOffset.UtcNow - last;
            var required = TimeSpan.FromSeconds(crawlDelaySeconds.Value);
            if (elapsed < required)
            {
                var wait = required - elapsed;
                _logger.Debug("Crawl-delay: waiting {Wait:N1}s before fetching {Domain}", wait.TotalSeconds, domain);
                await Task.Delay(wait, ct);
            }
        }
    }

    private void RecordFetch(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
            _lastFetch[uri.Host] = DateTimeOffset.UtcNow;
    }

    public void Dispose() => _http.Dispose();
}
