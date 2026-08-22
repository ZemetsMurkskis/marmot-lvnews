using Serilog;

namespace Pipeline.Cli;

/// <summary>Parsed invocation context handed to a command.</summary>
/// <param name="Logger">Serilog logger for the run.</param>
/// <param name="DryRun">True when <c>--dry-run</c> was passed: do no writes, no I/O.</param>
/// <param name="Args">Remaining arguments after the command name.</param>
public sealed record CommandContext(ILogger Logger, bool DryRun, IReadOnlyList<string> Args);
