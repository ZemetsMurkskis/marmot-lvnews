using System.Net;
using Pipeline.Ingest;
using Pipeline.Ingest.Http;
using Pipeline.Ingest.Rss;
using Serilog;

namespace Pipeline.Tests;

public class RssIngesterTests
{
    private static ILogger SilentLogger() => new LoggerConfiguration().CreateLogger();

    private static SourceDefinition RssSource(string? crawlDelay = null) => new()
    {
        Key = "test",
        Name = "Test",
        Homepage = "https://example.com",
        Lang = "lv",
        SourceType = "rss",
        RssUrl = "https://example.com/rss.xml",
        CheckedDate = "2026-08-14"
    };

    [Fact]
    public async Task Parses_rss2_feed_items()
    {
        const string rss = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<rss version=""2.0"">
  <channel>
    <title>Test Feed</title>
    <item>
      <title>Article One</title>
      <link>https://example.com/article/1</link>
      <description>Short description here.</description>
      <pubDate>Thu, 14 Aug 2026 10:00:00 +0000</pubDate>
    </item>
    <item>
      <title>Article Two</title>
      <link>https://example.com/article/2</link>
      <description>Another description.</description>
    </item>
  </channel>
</rss>";

        var handler = new FakeHttpHandler(rss, "application/rss+xml");
        var http = new HttpClient(handler);
        http.DefaultRequestHeaders.UserAgent.ParseAdd("lvnews-ingest/test");

        var robots = new RobotsChecker(http, SilentLogger());
        var fetcher = new HttpFetcher(http, robots, SilentLogger());
        var ingester = new RssIngester(fetcher, SilentLogger());

        var articles = new List<ArticleDto>();
        await foreach (var a in ingester.IngestAsync(RssSource(), CancellationToken.None))
            articles.Add(a);

        Assert.Equal(2, articles.Count);
        Assert.Equal("Article One", articles[0].Title);
        Assert.Equal("https://example.com/article/1", articles[0].Url);
        Assert.NotNull(articles[0].PublishedAt);
        Assert.Equal("Article Two", articles[1].Title);
    }

    [Fact]
    public async Task Strips_html_from_lede()
    {
        const string rss = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<rss version=""2.0"">
  <channel>
    <item>
      <title>Tagged</title>
      <link>https://example.com/1</link>
      <description><![CDATA[<p>Some <b>bold</b> text here.</p>]]></description>
    </item>
  </channel>
</rss>";

        var handler = new FakeHttpHandler(rss, "application/rss+xml");
        var http = new HttpClient(handler);
        http.DefaultRequestHeaders.UserAgent.ParseAdd("lvnews-ingest/test");

        var fetcher = new HttpFetcher(http, new RobotsChecker(http, SilentLogger()), SilentLogger());
        var ingester = new RssIngester(fetcher, SilentLogger());

        var articles = new List<ArticleDto>();
        await foreach (var a in ingester.IngestAsync(RssSource(), CancellationToken.None))
            articles.Add(a);

        Assert.Single(articles);
        Assert.DoesNotContain("<", articles[0].Lede ?? "");
        Assert.DoesNotContain(">", articles[0].Lede ?? "");
    }

    [Fact]
    public async Task Lede_is_truncated_to_200_chars()
    {
        var longDesc = new string('x', 300);
        var rss = $@"<?xml version=""1.0"" encoding=""UTF-8""?>
<rss version=""2.0"">
  <channel>
    <item>
      <title>Long</title>
      <link>https://example.com/long</link>
      <description>{longDesc}</description>
    </item>
  </channel>
</rss>";

        var handler = new FakeHttpHandler(rss, "application/rss+xml");
        var http = new HttpClient(handler);
        http.DefaultRequestHeaders.UserAgent.ParseAdd("lvnews-ingest/test");

        var fetcher = new HttpFetcher(http, new RobotsChecker(http, SilentLogger()), SilentLogger());
        var ingester = new RssIngester(fetcher, SilentLogger());

        var articles = new List<ArticleDto>();
        await foreach (var a in ingester.IngestAsync(RssSource(), CancellationToken.None))
            articles.Add(a);

        Assert.Single(articles);
        Assert.True(articles[0].Lede?.Length <= 200, "Lede must be ≤ 200 chars");
    }

    [Fact]
    public async Task Yields_nothing_on_fetch_error()
    {
        // Throw an exception to simulate a network error — bypasses Polly retry logic.
        var handler = new ThrowingHandler();
        var http = new HttpClient(handler);
        http.DefaultRequestHeaders.UserAgent.ParseAdd("lvnews-ingest/test");

        var fetcher = new HttpFetcher(http, new RobotsChecker(http, SilentLogger()), SilentLogger());
        var ingester = new RssIngester(fetcher, SilentLogger());

        var articles = new List<ArticleDto>();
        await foreach (var a in ingester.IngestAsync(RssSource(), CancellationToken.None))
            articles.Add(a);

        Assert.Empty(articles);
    }

    private sealed class ThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromException<HttpResponseMessage>(
                new HttpRequestException("Simulated network error"));
    }

    private sealed class FakeHttpHandler : HttpMessageHandler
    {
        private readonly string? _body;
        private readonly string? _contentType;
        private readonly HttpStatusCode _statusCode;

        public FakeHttpHandler(string? body, string? contentType,
            HttpStatusCode statusCode = HttpStatusCode.OK)
        {
            _body = body;
            _contentType = contentType;
            _statusCode = statusCode;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (_body == null)
            {
                return Task.FromResult(new HttpResponseMessage(_statusCode));
            }

            var response = new HttpResponseMessage(_statusCode)
            {
                Content = new StringContent(_body,
                    System.Text.Encoding.UTF8, _contentType ?? "text/xml")
            };
            return Task.FromResult(response);
        }
    }
}
