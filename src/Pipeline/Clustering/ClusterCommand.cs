using Pipeline.Cli;

namespace Pipeline.Clustering;

/// <summary>
/// Phase 2: embed <c>title + lede</c> and greedily cluster within a 48h window using
/// pgvector kNN; a Haiku merge-verifier arbitrates only borderline pairs. Stub in Phase 0.
/// </summary>
public sealed class ClusterCommand : IPipelineCommand
{
    public string Name => "cluster";

    public string Description => "Embed and cluster articles covering the same event.";

    public Task<int> ExecuteAsync(CommandContext context, CancellationToken cancellationToken)
    {
        context.Logger.Information(
            "cluster: not implemented yet (Phase 2).{DryRun}",
            context.DryRun ? " (dry-run)" : string.Empty);
        return Task.FromResult(ExitCodes.Success);
    }
}
