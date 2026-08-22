using Pipeline.Cli;

namespace Pipeline.Review;

/// <summary>
/// Phase 4: the human review queue — list drafts, then approve / edit / reject. The gate
/// between LLM output and publication. Stub in Phase 0.
/// </summary>
public sealed class ReviewCommand : IPipelineCommand
{
    public string Name => "review";

    public string Description => "Review draft summaries: approve / edit / reject.";

    public Task<int> ExecuteAsync(CommandContext context, CancellationToken cancellationToken)
    {
        context.Logger.Information(
            "review: not implemented yet (Phase 4).{DryRun}",
            context.DryRun ? " (dry-run)" : string.Empty);
        return Task.FromResult(ExitCodes.Success);
    }
}
