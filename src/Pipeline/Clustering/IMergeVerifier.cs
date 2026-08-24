namespace Pipeline.Clustering;

/// <summary>
/// Arbitrates borderline cluster merges: "same real-world event? yes/no".
/// Haiku-class only (CLAUDE.md) — called ONLY for pairs in the gray cosine band,
/// never for clearly-close or clearly-far pairs.
/// </summary>
public interface IMergeVerifier
{
    /// <summary>
    /// True if the two items (title + lede each) report the same real-world event.
    /// Implementations must log every call (model, tokens, purpose).
    /// </summary>
    Task<bool> IsSameEventAsync(string itemA, string itemB, CancellationToken ct);
}
