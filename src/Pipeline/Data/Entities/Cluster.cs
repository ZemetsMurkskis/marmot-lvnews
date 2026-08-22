namespace Pipeline.Data.Entities;

/// <summary>
/// A group of articles judged to cover the same real-world event. Membership is
/// conservative: a missed merge is acceptable, a wrong merge is not.
/// </summary>
public class Cluster
{
    public int Id { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<ClusterMember> Members { get; set; } = new List<ClusterMember>();

    public ICollection<Summary> Summaries { get; set; } = new List<Summary>();
}
