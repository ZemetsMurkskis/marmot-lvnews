using System.Net;
using Pipeline.Ingest.Http;
using Serilog;

namespace Pipeline.Tests;

public class RobotsCheckerTests
{
    private static ILogger SilentLogger() => new LoggerConfiguration().CreateLogger();

    private static HttpClient FakeHttp(string robotsTxt) =>
        new HttpClient(new FixedRobotsHandler(robotsTxt));

    [Fact]
    public async Task Wildcard_disallow_root_blocks_path()
    {
        var http = FakeHttp("User-agent: *\nDisallow: /\n");
        var checker = new RobotsChecker(http, SilentLogger());

        Assert.False(await checker.IsAllowedAsync("https://example.com/rss.xml", CancellationToken.None));
    }

    [Fact]
    public async Task Allows_path_not_in_disallow_list()
    {
        var http = FakeHttp("User-agent: *\nDisallow: /private/\n");
        var checker = new RobotsChecker(http, SilentLogger());

        Assert.True(await checker.IsAllowedAsync("https://example.com/rss.xml", CancellationToken.None));
    }

    [Fact]
    public async Task Empty_robots_txt_allows_all()
    {
        var http = FakeHttp("");
        var checker = new RobotsChecker(http, SilentLogger());

        Assert.True(await checker.IsAllowedAsync("https://example.com/rss.xml", CancellationToken.None));
    }

    [Fact]
    public async Task Caches_robots_txt_per_domain()
    {
        var handler = new FixedRobotsHandler("User-agent: *\nDisallow: /\n");
        var http = new HttpClient(handler);
        var checker = new RobotsChecker(http, SilentLogger());

        await checker.IsAllowedAsync("https://example.com/page1", CancellationToken.None);
        await checker.IsAllowedAsync("https://example.com/page2", CancellationToken.None);

        Assert.Equal(1, handler.RequestCount);
    }

    private sealed class FixedRobotsHandler : HttpMessageHandler
    {
        private readonly string _robotsTxt;
        public int RequestCount { get; private set; }

        public FixedRobotsHandler(string robotsTxt) => _robotsTxt = robotsTxt;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestCount++;
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(_robotsTxt, System.Text.Encoding.UTF8, "text/plain")
            };
            return Task.FromResult(response);
        }
    }
}
