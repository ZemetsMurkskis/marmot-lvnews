namespace Pipeline.Cli;

/// <summary>Process exit codes for the pipeline CLI.</summary>
public static class ExitCodes
{
    public const int Success = 0;

    /// <summary>Reserved for an unhandled exception (set in Program).</summary>
    public const int Error = 1;

    /// <summary>Bad/unknown command or arguments.</summary>
    public const int Usage = 2;
}
