namespace Pipeline.Clustering;

/// <summary>
/// All clustering tunables in one place — no magic numbers elsewhere (user tunes these
/// empirically). Distances are pgvector cosine distance (<c>&lt;=&gt;</c>): 0 = identical.
/// Observed on real data: tight clusters ~0.03–0.07, "related but distinct" starts ~0.09.
/// </summary>
public sealed record ClusteringOptions
{
    /// <summary>Merge cut used when a pair is NOT arbitrated by the verifier.</summary>
    public double ClusterCosineThreshold { get; init; } = 0.08;

    /// <summary>Below this, pairs are clearly the same event — merged without the verifier.</summary>
    public double GrayBandLow { get; init; } = 0.07;

    /// <summary>Above this, pairs are clearly distinct — never merged, verifier never asked.</summary>
    public double GrayBandHigh { get; init; } = 0.12;

    /// <summary>Two articles may share a cluster only if published within this many hours.</summary>
    public int WindowHours { get; init; } = 48;

    /// <summary>Telegram posts with less than this much non-URL text are excluded (conservative).</summary>
    public int MinTelegramTextChars { get; init; } = 40;
}
