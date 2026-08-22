namespace Pipeline.Cli;

/// <summary>A pipeline subcommand (ingest, cluster, summarize, render, review, publish).</summary>
public interface IPipelineCommand
{
    /// <summary>Command name as typed on the CLI.</summary>
    string Name { get; }

    /// <summary>One-line description for the usage listing.</summary>
    string Description { get; }

    Task<int> ExecuteAsync(CommandContext context, CancellationToken cancellationToken);
}
