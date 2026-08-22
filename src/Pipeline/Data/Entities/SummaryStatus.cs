namespace Pipeline.Data.Entities;

/// <summary>
/// Review state of an LLM-written summary. Only <see cref="Approved"/> summaries may
/// render — nothing auto-publishes (human publish gate, PLAN hard constraint #6).
/// Persisted as lowercase text (<c>draft</c> / <c>approved</c> / <c>rejected</c>).
/// </summary>
public enum SummaryStatus
{
    Draft,
    Approved,
    Rejected,
}
