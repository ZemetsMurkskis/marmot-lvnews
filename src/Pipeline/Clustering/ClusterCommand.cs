using Pipeline.Cli;
using Pipeline.Data;

namespace Pipeline.Clustering;

/// <summary>
/// Phase 2b: greedily cluster embedded articles within a sliding time window using
/// pgvector kNN; a Haiku merge-verifier arbitrates only gray-band pairs.
/// Idempotent — only articles without a cluster membership are processed.
/// </summary>
public sealed class ClusterCommand : IPipelineCommand
{
    private readonly IClusterStore? _store;
    private readonly IMergeVerifier? _verifier;
    private readonly ClusteringOptions _options;

    public ClusterCommand(IClusterStore store, IMergeVerifier? verifier, ClusteringOptions options)
    {
        _store = store;
        _verifier = verifier;
        _options = options;
    }

    // Parameterless ctor for dry-run stub (used in check.sh and CommandRouterTests)
    public ClusterCommand()
    {
        _store = null;
        _verifier = null;
        _options = new ClusteringOptions();
    }

    public string Name => "cluster";

    public string Description => "Cluster embedded articles covering the same event.";

    public async Task<int> ExecuteAsync(CommandContext context, CancellationToken cancellationToken)
    {
        if (context.DryRun)
        {
            context.Logger.Information(
                "cluster --dry-run: threshold={Threshold}, grayBand=[{Low},{High}], " +
                "window={Window}h, verifier={Verifier}. No I/O performed.",
                _options.ClusterCosineThreshold, _options.GrayBandLow, _options.GrayBandHigh,
                _options.WindowHours, _verifier is null ? "none (threshold-only)" : "haiku");
            return ExitCodes.Success;
        }

        if (_store == null)
        {
            context.Logger.Error(
                "cluster: no store configured. Run with --dry-run or ensure DB is reachable.");
            return ExitCodes.Error;
        }

        if (_verifier is null)
        {
            context.Logger.Warning(
                "cluster: no merge verifier configured (LVNEWS_LLM_API_KEY unset) — " +
                "gray-band pairs will be decided by threshold alone.");
        }

        var engine = new ClusteringEngine(_store, _verifier, _options, context.Logger);

        var assign = await engine.AssignAsync(cancellationToken);
        context.Logger.Information(
            "cluster phase 1 (assign): {Clustered} clustered ({Merged} merged, {New} new clusters), " +
            "{Filtered} filtered, {VerifierCalls} verifier calls",
            assign.Clustered, assign.Merged, assign.NewClusters,
            assign.Filtered, assign.VerifierCalls);

        var merge = await engine.MergeClustersAsync(cancellationToken);
        context.Logger.Information(
            "cluster phase 2 (merge): {Merged} clusters merged, {VerifierCalls} verifier calls",
            merge.ClustersMerged, merge.VerifierCalls);

        return ExitCodes.Success;
    }
}
