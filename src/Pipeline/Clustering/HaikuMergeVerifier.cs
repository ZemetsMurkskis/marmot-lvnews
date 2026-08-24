using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Serilog;

namespace Pipeline.Clustering;

/// <summary>
/// Haiku 4.5 merge verifier via the Anthropic Messages API (raw HttpClient — BCL only,
/// per the approved-packages rule). Only title + lede are sent; full_text never leaves
/// the machine (CLAUDE.md invariant). Every call is Serilog-logged with model, tokens,
/// and purpose. Answers are parsed conservatively: anything but a clear "yes" is a no.
/// </summary>
public sealed class HaikuMergeVerifier : IMergeVerifier
{
    private const string Model = "claude-haiku-4-5";

    private const string SystemPrompt =
        "You judge whether two news items report the same real-world event. " +
        "The items may be in different languages (e.g. Latvian and Russian). " +
        "Answer with exactly one word: yes or no.";

    private readonly HttpClient _http;
    private readonly ILogger _logger;

    public HaikuMergeVerifier(HttpClient http, ILogger logger)
    {
        _http = http;
        _logger = logger;
    }

    public async Task<bool> IsSameEventAsync(string itemA, string itemB, CancellationToken ct)
    {
        var request = new
        {
            model = Model,
            max_tokens = 8,
            temperature = 0,
            system = SystemPrompt,
            messages = new[]
            {
                new
                {
                    role = "user",
                    content = $"Item A:\n{itemA}\n\nItem B:\n{itemB}\n\nSame real-world event?"
                },
            },
        };

        var response = await _http.PostAsJsonAsync("/v1/messages", request, ct);
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<MessagesResponse>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Anthropic API returned null body");

        var answer = body.Content.FirstOrDefault(c => c.Type == "text")?.Text?.Trim() ?? "";
        var isSame = answer.StartsWith("yes", StringComparison.OrdinalIgnoreCase);

        _logger.Information(
            "LLM call: model={Model} purpose=merge-verification inputTokens={Input} outputTokens={Output} answer={Answer}",
            Model, body.Usage?.InputTokens ?? 0, body.Usage?.OutputTokens ?? 0, answer);

        return isSame;
    }

    private sealed class MessagesResponse
    {
        [JsonPropertyName("content")]
        public List<ContentBlock> Content { get; set; } = [];

        [JsonPropertyName("usage")]
        public UsageInfo? Usage { get; set; }
    }

    private sealed class ContentBlock
    {
        [JsonPropertyName("type")]
        public string? Type { get; set; }

        [JsonPropertyName("text")]
        public string? Text { get; set; }
    }

    private sealed class UsageInfo
    {
        [JsonPropertyName("input_tokens")]
        public int InputTokens { get; set; }

        [JsonPropertyName("output_tokens")]
        public int OutputTokens { get; set; }
    }
}
