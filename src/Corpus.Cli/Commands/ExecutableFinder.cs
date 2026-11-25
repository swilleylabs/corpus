namespace Corpus.Cli.Commands;

/// <summary>Whether a command can be started, the way `corpus open` starts the editor.</summary>
internal static class ExecutableFinder
{
    public static bool Exists(string command) =>
        Exists(command, Environment.GetEnvironmentVariable("PATH"), Environment.GetEnvironmentVariable("PATHEXT"), File.Exists);

    /// <summary>
    /// A path (absolute, or containing a directory separator) must exist as a file;
    /// a bare name must be found in one of the PATH folders, trying PATHEXT extensions on Windows.
    /// </summary>
    internal static bool Exists(string command, string? path, string? pathExt, Func<string, bool> fileExists)
    {
        if (string.IsNullOrWhiteSpace(command))
            return false;

        if (Path.IsPathRooted(command) || command.Contains('/') || command.Contains('\\'))
            return fileExists(command);

        var extensions = new List<string> { "" };
        if (!string.IsNullOrEmpty(pathExt))
            extensions.AddRange(pathExt.Split(';', StringSplitOptions.RemoveEmptyEntries));

        return (path ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Any(dir => extensions.Any(ext => fileExists(Path.Combine(dir, command + ext))));
    }
}
