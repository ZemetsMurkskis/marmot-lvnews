namespace Pipeline.Data.Entities;

/// <summary>
/// An LLM-written summary of a cluster, always in draft until a human approves it.
/// Produced only by Haiku-class runtime models (never a flagship).
/// </summary>
public class Summary
{
    public int Id { get; set; }

    public int ClusterId { get; set; }
    public Cluster Cluster { get; set; } = null!;

    /// <summary>Language of the summary body, e.g. <c>lv</c>.</summary>
    public string Lang { get; set; } = null!;

    public string Body { get; set; } = null!;

    public SummaryStatus Status { get; set; } = SummaryStatus.Draft;

    /// <summary>The model that produced this summary (logged for auditing).</summary>
    public string? ModelName { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? ReviewedAt { get; set; }
}
