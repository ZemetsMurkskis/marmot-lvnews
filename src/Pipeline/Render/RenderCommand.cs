using Pipeline.Cli;

namespace Pipeline.Render;

/// <summary>
/// Phase 3: render Scriban templates into <c>dist/</c> (home, cluster/coverage matrix,
/// blindspots, outlet index, methodology, corrections). Only <c>approved</c> summaries
/// render, and public output is capped at headline + &lt;=200-char lede. Stub in Phase 0.
/// </summary>
public sealed class RenderCommand : IPipelineCommand
{
    public string Name => "render";

    public string Description => "Render the static site into dist/.";

    public Task<int> ExecuteAsync(CommandContext context, CancellationToken cancellationToken)
    {
        context.Logger.Information(
            "render: not implemented yet (Phase 3).{DryRun}",
            context.DryRun ? " (dry-run)" : string.Empty);
        return Task.FromResult(ExitCodes.Success);
    }
}
