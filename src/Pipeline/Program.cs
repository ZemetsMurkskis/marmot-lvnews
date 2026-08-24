using Microsoft.EntityFrameworkCore;
using Npgsql;
using Pipeline.Cli;
using Pipeline.Clustering;
using Pipeline.Config;
using Pipeline.Data;
using Pipeline.Embeddings;
using Pipeline.Ingest;
using Pipeline.Ingest.Http;
using Pipeline.Ingest.Rss;
using Pipeline.Ingest.Telegram;
using Pipeline.Render;
using Pipeline.Review;
using Pipeline.Summarize;
using Serilog;
using Serilog.Events;

// Load .env into the process environment before anything reads config.
DotEnv.Load();

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Debug()
    .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .WriteTo.Console(
        outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}")
    .WriteTo.File(
        "logs/pipeline-.log",
        rollingInterval: RollingInterval.Day,
        outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj}{NewLine}{Exception}")
    .CreateLogger();

try
{
    // Build DB options from env or fall back to placeholder (dry-run still works without DB).
    var connStr = Environment.GetEnvironmentVariable("LVNEWS_DB_CONNECTION")
                  ?? "Host=localhost;Port=5432;Database=lvnews;Username=lvnews;Password=placeholder";

    var dbOptions = new DbContextOptionsBuilder<AppDbContext>()
        .UseNpgsql(connStr, o => o.UseVector())
        .Options;

    // Shared HTTP client with honest User-Agent (CLAUDE.md: "Honest User-Agent").
    var httpClient = new System.Net.Http.HttpClient();
    httpClient.DefaultRequestHeaders.UserAgent.ParseAdd(HttpFetcher.UserAgent);
    httpClient.Timeout = TimeSpan.FromSeconds(30);

    var robotsChecker = new RobotsChecker(httpClient, Log.Logger);
    var fetcher = new HttpFetcher(httpClient, robotsChecker, Log.Logger);

    var sourcesYaml = FindSourcesYaml();
    var sourceLoader = new SourceLoader(sourcesYaml, Log.Logger);
    var rssIngester = new RssIngester(fetcher, Log.Logger);
    var extractor = new ArticleExtractor(fetcher, Log.Logger);
    var telegramIngester = new TelegramIngester(Log.Logger);
    var articleRepo = new ArticleRepository(dbOptions, Log.Logger);

    var embedUrl = Environment.GetEnvironmentVariable("LVNEWS_EMBED_URL") ?? "http://localhost:8000";
    var embedHttpClient = new System.Net.Http.HttpClient
    {
        BaseAddress = new Uri(embedUrl),
        Timeout = Timeout.InfiniteTimeSpan,   // CPU inference can take minutes per batch
    };
    var embeddingProvider = new SidecarEmbeddingProvider(embedHttpClient, Log.Logger);

    // Haiku merge verifier (CLAUDE.md: Haiku-class only, never a flagship) — only when
    // the Anthropic API key is set; otherwise clustering runs threshold-only.
    IMergeVerifier? mergeVerifier = null;
    var llmApiKey = Environment.GetEnvironmentVariable("LVNEWS_LLM_API_KEY");
    if (!string.IsNullOrEmpty(llmApiKey))
    {
        var anthropicClient = new System.Net.Http.HttpClient
        {
            BaseAddress = new Uri("https://api.anthropic.com"),
            Timeout = TimeSpan.FromSeconds(60),
        };
        anthropicClient.DefaultRequestHeaders.Add("x-api-key", llmApiKey);
        anthropicClient.DefaultRequestHeaders.Add("anthropic-version", "2023-06-01");
        mergeVerifier = new HaikuMergeVerifier(anthropicClient, Log.Logger);
    }

    var router = new CommandRouter(new IPipelineCommand[]
    {
        new IngestCommand(sourceLoader, rssIngester, extractor, telegramIngester, articleRepo),
        new EmbedCommand(embeddingProvider, articleRepo),
        new ClusterCommand(articleRepo, mergeVerifier, new ClusteringOptions()),
        new SummarizeCommand(),
        new RenderCommand(),
        new ReviewCommand(),
        new PublishCommand(),
    });

    return await router.RunAsync(args, Log.Logger);
}
catch (Exception ex)
{
    Log.Fatal(ex, "Unhandled exception");
    return ExitCodes.Error;
}
finally
{
    Log.CloseAndFlush();
}

static string FindSourcesYaml()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir != null)
    {
        var candidate = Path.Combine(dir.FullName, "sources.yaml");
        if (File.Exists(candidate)) return candidate;
        dir = dir.Parent;
    }
    return "sources.yaml";
}
