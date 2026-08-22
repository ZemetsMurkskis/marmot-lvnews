namespace Pipeline.Data.Entities;

/// <summary>Join row: an <see cref="Article"/> belonging to a <see cref="Cluster"/>.</summary>
public class ClusterMember
{
    public int ClusterId { get; set; }
    public Cluster Cluster { get; set; } = null!;

    public long ArticleId { get; set; }
    public Article Article { get; set; } = null!;

    public DateTimeOffset AddedAt { get; set; }
}
