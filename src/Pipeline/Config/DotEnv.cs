namespace Pipeline.Config;

/// <summary>
/// Minimal .env loader (BCL only — no NuGet dependency). Walks up from the working
/// directory to find a <c>.env</c> file and sets each KEY=VALUE as a process environment
/// variable. Existing environment variables are NOT overridden, so real env / launch
/// settings always win over the file. Secrets live only in .env (gitignored); .env.example
/// documents the names.
/// </summary>
public static class DotEnv
{
    public static void Load()
    {
        var path = FindEnvFile();
        if (path is null) return;

        foreach (var raw in File.ReadAllLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;

            var eq = line.IndexOf('=');
            if (eq <= 0) continue;

            var key = line[..eq].Trim();
            var value = line[(eq + 1)..].Trim();

            // Strip a single pair of surrounding quotes, if present.
            if (value.Length >= 2 &&
                ((value[0] == '"' && value[^1] == '"') || (value[0] == '\'' && value[^1] == '\'')))
            {
                value = value[1..^1];
            }

            // Do not override anything already set in the real environment.
            if (Environment.GetEnvironmentVariable(key) is null)
                Environment.SetEnvironmentVariable(key, value);
        }
    }

    private static string? FindEnvFile()
    {
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, ".env");
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        return null;
    }
}
