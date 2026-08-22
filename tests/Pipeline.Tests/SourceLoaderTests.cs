using Pipeline.Ingest;
using Serilog;

namespace Pipeline.Tests;

public class SourceLoaderTests
{
    private static ILogger SilentLogger() => new LoggerConfiguration().CreateLogger();

    private static string WriteTempYaml(string content)
    {
        var path = Path.Combine(Path.GetTempPath(), $"lvnews_test_{Guid.NewGuid():N}.yaml");
        File.WriteAllText(path, content);
        return path;
    }

    [Fact]
    public void Load_parses_rss_entry()
    {
        var yaml = @"
sources:
  - key: test_rss
    name: Test RSS
    homepage: https://example.com
    lang: lv
    source_type: rss
    rss_url: https://example.com/rss.xml
    channel: null
    crawl_delay_seconds: 5
    checked_date: '2026-08-14'
";
        var path = WriteTempYaml(yaml);
        try
        {
            var loader = new SourceLoader(path, SilentLogger());
            var sources = loader.Load();

            Assert.Single(sources);
            var s = sources[0];
            Assert.Equal("test_rss", s.Key);
            Assert.Equal("lv", s.Lang);
            Assert.Equal("rss", s.SourceType);
            Assert.Equal("https://example.com/rss.xml", s.RssUrl);
            Assert.Equal(5, s.CrawlDelaySeconds);
            Assert.Equal("2026-08-14", s.CheckedDate);
            Assert.True(s.IsCleared);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Load_parses_telegram_entry()
    {
        var yaml = @"
sources:
  - key: tg_test
    name: Test Telegram
    homepage: https://t.me/test
    lang: ru
    source_type: telegram
    rss_url: null
    channel: testchannel
    crawl_delay_seconds: null
    checked_date: null
";
        var path = WriteTempYaml(yaml);
        try
        {
            var loader = new SourceLoader(path, SilentLogger());
            var sources = loader.Load();

            Assert.Single(sources);
            var s = sources[0];
            Assert.Equal("telegram", s.SourceType);
            Assert.Equal("testchannel", s.Channel);
            Assert.Null(s.RssUrl);
            Assert.Null(s.CheckedDate);
            Assert.False(s.IsCleared);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void LoadCleared_excludes_uncleared_sources()
    {
        var yaml = @"
sources:
  - key: cleared
    name: Cleared
    homepage: https://example.com
    lang: lv
    source_type: rss
    rss_url: https://example.com/rss.xml
    channel: null
    crawl_delay_seconds: null
    checked_date: '2026-08-14'

  - key: uncleared
    name: Uncleared
    homepage: https://example.com
    lang: lv
    source_type: rss
    rss_url: https://example.com/rss2.xml
    channel: null
    crawl_delay_seconds: null
    checked_date: null
";
        var path = WriteTempYaml(yaml);
        try
        {
            var loader = new SourceLoader(path, SilentLogger());
            var cleared = loader.LoadCleared();

            Assert.Single(cleared);
            Assert.Equal("cleared", cleared[0].Key);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void LoadCleared_excludes_rss_with_no_url()
    {
        var yaml = @"
sources:
  - key: no_url
    name: No URL
    homepage: https://example.com
    lang: lv
    source_type: rss
    rss_url: null
    channel: null
    crawl_delay_seconds: null
    checked_date: '2026-08-14'
";
        var path = WriteTempYaml(yaml);
        try
        {
            var loader = new SourceLoader(path, SilentLogger());
            Assert.Empty(loader.LoadCleared());
        }
        finally
        {
            File.Delete(path);
        }
    }
}
