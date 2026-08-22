using Serilog;

namespace Pipeline.Cli;

/// <summary>Parses argv, selects a command, and dispatches it. BCL-only (no CLI package).</summary>
public sealed class CommandRouter
{
    private readonly IReadOnlyDictionary<string, IPipelineCommand> _commands;

    public CommandRouter(IEnumerable<IPipelineCommand> commands)
    {
        _commands = commands.ToDictionary(c => c.Name, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>All registered commands, ordered by name.</summary>
    public IReadOnlyList<IPipelineCommand> Commands =>
        _commands.Values.OrderBy(c => c.Name, StringComparer.Ordinal).ToList();

    public async Task<int> RunAsync(
        string[] args,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        if (args.Length == 0)
        {
            logger.Error("No command given.");
            PrintUsage(logger);
            return ExitCodes.Usage;
        }

        var name = args[0];
        if (name is "-h" or "--help" or "help")
        {
            PrintUsage(logger);
            return ExitCodes.Success;
        }

        if (!_commands.TryGetValue(name, out var command))
        {
            logger.Error("Unknown command: {Command}", name);
            PrintUsage(logger);
            return ExitCodes.Usage;
        }

        var rest = args.Skip(1).ToArray();
        var dryRun = rest.Any(a => string.Equals(a, "--dry-run", StringComparison.OrdinalIgnoreCase));
        var context = new CommandContext(logger, dryRun, rest);

        logger.Information("Running command '{Command}' (dry-run: {DryRun})", command.Name, dryRun);
        return await command.ExecuteAsync(context, cancellationToken).ConfigureAwait(false);
    }

    private void PrintUsage(ILogger logger)
    {
        logger.Information("Usage: dotnet run --project src/Pipeline -- <command> [--dry-run]");
        logger.Information("Commands:");
        foreach (var command in Commands)
        {
            logger.Information("  {Name,-10} {Description}", command.Name, command.Description);
        }
    }
}
