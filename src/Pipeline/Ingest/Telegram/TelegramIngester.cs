using System.Runtime.CompilerServices;
using Serilog;
using TL;
using WTelegram;

namespace Pipeline.Ingest.Telegram;

/// <summary>
/// Reads public Telegram channel posts via WTelegramClient (read-only, personal account).
/// Credentials come from environment only (CLAUDE.md invariant).
/// Session is persisted to the gitignored data/telegram.session file.
/// </summary>
public sealed class TelegramIngester
{
    private const string SessionPath = "data/telegram.session";
    private readonly ILogger _logger;

    public TelegramIngester(ILogger logger)
    {
        _logger = logger;
        Directory.CreateDirectory("data");
    }

    public async IAsyncEnumerable<ArticleDto> IngestAsync(
        SourceDefinition source,
        DateTimeOffset since,
        [EnumeratorCancellation] CancellationToken ct)
    {
        var apiIdStr = Environment.GetEnvironmentVariable("LVNEWS_TELEGRAM_API_ID");
        var apiHash = Environment.GetEnvironmentVariable("LVNEWS_TELEGRAM_API_HASH");

        if (string.IsNullOrEmpty(apiIdStr) || !int.TryParse(apiIdStr, out var apiId)
            || string.IsNullOrEmpty(apiHash))
        {
            _logger.Warning(
                "Telegram credentials not set (LVNEWS_TELEGRAM_API_ID / LVNEWS_TELEGRAM_API_HASH); " +
                "skipping Telegram ingest");
            yield break;
        }

        // Collect articles into a list first (cannot yield inside try/catch).
        List<ArticleDto> articles;
        try
        {
            using var client = new Client(Config(apiId.ToString(), apiHash));
            await client.LoginUserIfNeeded();
            articles = await IngestChannelAsync(client, source, since.UtcDateTime, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Telegram ingest failed for {Key} (@{Channel})", source.Key, source.Channel);
            yield break;
        }

        foreach (var a in articles)
            yield return a;
    }

    private async Task<List<ArticleDto>> IngestChannelAsync(
        Client client, SourceDefinition source, DateTime sinceUtc, CancellationToken ct)
    {
        var channelHandle = source.Channel!.TrimStart('@');

        // Resolve the public channel by handle. Second arg is an optional referer.
        var resolved = await client.Contacts_ResolveUsername(channelHandle, "");
        if (resolved?.Channel is not Channel channel)
        {
            _logger.Warning("Could not resolve Telegram channel @{Channel}", channelHandle);
            return [];
        }

        var inputPeer = new InputPeerChannel(channel.id, channel.access_hash);

        // Fetch up to 200 recent messages. offset_date = default(DateTime) means no offset.
        var history = await client.Messages_GetHistory(
            inputPeer,
            offset_id: 0,
            offset_date: default,
            add_offset: 0,
            limit: 200,
            max_id: 0,
            min_id: 0,
            hash: 0L);

        var results = new List<ArticleDto>();
        var fetched = DateTimeOffset.UtcNow;

        foreach (var msgBase in history.Messages)
        {
            ct.ThrowIfCancellationRequested();

            if (msgBase is not Message m) continue;
            if (string.IsNullOrWhiteSpace(m.message)) continue;
            if (m.date < sinceUtc) break;

            var url = $"https://t.me/{channelHandle}/{m.id}";
            var text = m.message;
            var firstLine = text.Split('\n', 2)[0].Trim();
            var title = firstLine.Length > 0 ? Truncate(firstLine, 256) : $"Post {m.id}";
            var lede = Truncate(text, 200);
            var published = new DateTimeOffset(m.date, TimeSpan.Zero);

            results.Add(new ArticleDto(url, title, lede, null, source.Lang, published, fetched));
        }

        _logger.Information(
            "Telegram @{Channel}: {Count} posts since {Since:u}",
            channelHandle, results.Count, sinceUtc);

        return results;
    }

    private Func<string, string?> Config(string apiId, string apiHash) => what => what switch
    {
        "api_id" => apiId,
        "api_hash" => apiHash,
        "session_pathname" => SessionPath,
        "phone_number" => Environment.GetEnvironmentVariable("LVNEWS_TELEGRAM_PHONE")
                          ?? ReadConsole("Telegram phone (with country code): "),
        "verification_code" => ReadConsole("Verification code: "),
        "password" => ReadConsole("2FA password (if set, else Enter): "),
        _ => null
    };

    private static string ReadConsole(string prompt)
    {
        Console.Write(prompt);
        return Console.ReadLine() ?? string.Empty;
    }

    private static string Truncate(string text, int max) =>
        text.Length <= max ? text : text[..max];
}
