using Pipeline.Clustering;
using Pipeline.Data;

namespace Pipeline.Tests;

public class TelegramPreFilterTests
{
    private static readonly ClusteringOptions Options = new();

    private static ArticleForClustering Telegram(string title, string? lede = null) =>
        new(1, title, lede, "telegram", DateTimeOffset.UtcNow);

    private static ArticleForClustering Rss(string title, string? lede = null) =>
        new(1, title, lede, "rss", DateTimeOffset.UtcNow);

    [Fact]
    public void Excludes_empty_telegram_post()
    {
        Assert.True(TelegramPreFilter.ShouldExclude(Telegram(""), Options));
        Assert.True(TelegramPreFilter.ShouldExclude(Telegram("   "), Options));
    }

    [Fact]
    public void Excludes_url_only_telegram_post()
    {
        Assert.True(TelegramPreFilter.ShouldExclude(
            Telegram("https://www.instagram.com/p/DEjq4iZOTImB2/"), Options));
        Assert.True(TelegramPreFilter.ShouldExclude(
            Telegram("www.example.com/story"), Options));
    }

    [Fact]
    public void Excludes_short_telegram_post()
    {
        Assert.True(TelegramPreFilter.ShouldExclude(Telegram("Skaties video!"), Options));
    }

    [Fact]
    public void Excludes_short_text_with_url_padding()
    {
        // The URL must not count toward the minimum text length.
        Assert.True(TelegramPreFilter.ShouldExclude(
            Telegram("Jauns video https://youtube.com/watch?v=aaaaaaaaaaaaaaaaaaaaaaaaaaa"),
            Options));
    }

    [Fact]
    public void Keeps_telegram_post_with_enough_text()
    {
        Assert.False(TelegramPreFilter.ShouldExclude(
            Telegram(
                "Rīgas domes ārkārtas sēdē šodien apstiprināts pilsētas budžets nākamajam gadam"),
            Options));
    }

    [Fact]
    public void Counts_title_and_lede_together()
    {
        Assert.False(TelegramPreFilter.ShouldExclude(
            Telegram("Ārkārtas ziņa", "Valdība lēmusi par jauniem atbalsta pasākumiem iedzīvotājiem"),
            Options));
    }

    [Fact]
    public void Never_filters_rss_articles()
    {
        Assert.False(TelegramPreFilter.ShouldExclude(Rss(""), Options));
        Assert.False(TelegramPreFilter.ShouldExclude(Rss("https://example.com only"), Options));
        Assert.False(TelegramPreFilter.ShouldExclude(Rss("Short"), Options));
    }
}
