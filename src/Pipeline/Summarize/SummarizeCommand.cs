using Pipeline.Cli;

namespace Pipeline.Summarize;

/// <summary>
/// Phase 4: draft Latvian cluster summaries via a Haiku-class <c>ISummarizer</c>.
/// Output is always <c>draft</c> until a human approves it. Stub in Phase 0.
/// </summary>
public sealed class SummarizeCommand : IPipelineCommand
{
    public string Name => "summarize";

    public string Description => "Draft cluster summaries (Haiku-class; always review-gated).";

    public Task<int> ExecuteAsync(CommandContext context, CancellationToken cancellationToken)
    {
        context.Logger.Information(
            "summarize: not implemented yet (Phase 4).{DryRun}",
            context.DryRun ? " (dry-run)" : string.Empty);
        return Task.FromResult(ExitCodes.Success);
    }
}
