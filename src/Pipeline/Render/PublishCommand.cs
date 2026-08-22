using Pipeline.Cli;

namespace Pipeline.Render;

/// <summary>
/// Phase 3+: publish the rendered <c>dist/</c> to the Pages repo. Human-run only — never
/// auto-publishes (PLAN hard constraint #6). Stub in Phase 0.
/// </summary>
public sealed class PublishCommand : IPipelineCommand
{
    public string Name => "publish";

    public string Description => "Push the rendered site to the Pages repo (human-run only).";

    public Task<int> ExecuteAsync(CommandContext context, CancellationToken cancellationToken)
    {
        context.Logger.Information(
            "publish: not implemented yet (Phase 3+).{DryRun}",
            context.DryRun ? " (dry-run)" : string.Empty);
        return Task.FromResult(ExitCodes.Success);
    }
}
