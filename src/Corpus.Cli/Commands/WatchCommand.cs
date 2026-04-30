using Corpus.Core.IO;
using SystemConsole = System.Console;

namespace Corpus.Cli.Commands;

public class WatchCommand(
    IConsole console,
    IFileSystem fileSystem) : ICommand
{
    public bool Use(string command)
    {
        return command.Equals("watch", StringComparison.CurrentCultureIgnoreCase);
    }

    public int Execute(string[] args)
    {
        var findResult = fileSystem.FindCorpusRoot(Directory.GetCurrentDirectory());
        if (findResult is null)
        {
            console.WriteLineError("No .corpus directory found. Run `corpus init` first.");
            return 3;
        }

        if (!TryParseLimit(args, out var limit, out var parseError))
        {
            console.WriteLineError(parseError);
            console.WriteLineError("Usage: corpus watch [--limit <n>]");
            return 2;
        }

        try
        {
            var root = findResult.Root;
            var stopSignal = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var observedCount = 0;

            using var watcher = new FileSystemWatcher(root, "*.md");
            watcher.IncludeSubdirectories = true;
            watcher.NotifyFilter = NotifyFilters.FileName
                                   | NotifyFilters.LastWrite
                                   | NotifyFilters.CreationTime
                                   | NotifyFilters.Size;

            FileSystemEventHandler onCreated = (_, e) =>
                HandleEvent("CREATED", root, e.FullPath, limit, ref observedCount, stopSignal);

            FileSystemEventHandler onChanged = (_, e) =>
                HandleEvent("UPDATED", root, e.FullPath, limit, ref observedCount, stopSignal);

            FileSystemEventHandler onDeleted = (_, e) =>
                HandleEvent("DELETED", root, e.FullPath, limit, ref observedCount, stopSignal);

            RenamedEventHandler onRenamed = (_, e) =>
            {
                if (IsIgnored(e.FullPath))
                    return;

                var oldPath = ToRelativePathOrOriginal(root, e.OldFullPath);
                var newPath = ToRelativePathOrOriginal(root, e.FullPath);
                var count = Interlocked.Increment(ref observedCount);

                console.WriteLine($"[{DateTime.Now:HH:mm:ss}] RENAMED  {oldPath} -> {newPath}");

                if (limit.HasValue && count >= limit.Value)
                    stopSignal.TrySetResult(true);
            };

            ErrorEventHandler onError = (_, e) =>
            {
                console.WriteLineError($"[{DateTime.Now:HH:mm:ss}] WATCHER ERROR: {e.GetException().Message}");
            };

            ConsoleCancelEventHandler cancelHandler = (_, e) =>
            {
                e.Cancel = true;
                stopSignal.TrySetResult(true);
            };

            watcher.Created += onCreated;
            watcher.Changed += onChanged;
            watcher.Deleted += onDeleted;
            watcher.Renamed += onRenamed;
            watcher.Error += onError;
            SystemConsole.CancelKeyPress += cancelHandler;

            try
            {
                console.WriteLine($"Watching {root}");
                console.WriteLine("Events: created, updated, deleted, renamed (*.md)");
                console.WriteLine(limit.HasValue
                    ? $"Will stop after {limit.Value} event(s)."
                    : "Press Ctrl+C to stop.");

                watcher.EnableRaisingEvents = true;
                stopSignal.Task.GetAwaiter().GetResult();

                console.WriteLine($"Stopped watcher after {observedCount} event(s).");
                return 0;
            }
            finally
            {
                watcher.EnableRaisingEvents = false;
                watcher.Created -= onCreated;
                watcher.Changed -= onChanged;
                watcher.Deleted -= onDeleted;
                watcher.Renamed -= onRenamed;
                watcher.Error -= onError;
                SystemConsole.CancelKeyPress -= cancelHandler;
            }
        }
        catch (UnauthorizedAccessException ex)
        {
            console.WriteLineError($"Permission denied: {ex.Message}");
            return 5;
        }
        catch (Exception ex)
        {
            console.WriteLineError($"Watch failed: {ex.Message}");
            return 1;
        }
    }

    private void HandleEvent(
        string kind,
        string root,
        string fullPath,
        int? limit,
        ref int observedCount,
        TaskCompletionSource<bool> stopSignal)
    {
        if (IsIgnored(fullPath))
            return;

        var relativePath = ToRelativePathOrOriginal(root, fullPath);
        var count = Interlocked.Increment(ref observedCount);

        console.WriteLine($"[{DateTime.Now:HH:mm:ss}] {kind,-8} {relativePath}");

        if (limit.HasValue && count >= limit.Value)
            stopSignal.TrySetResult(true);
    }

    private static string ToRelativePathOrOriginal(string root, string fullPath)
    {
        try
        {
            return Path.GetRelativePath(root, fullPath);
        }
        catch
        {
            return fullPath;
        }
    }

    private static bool IsIgnored(string fullPath)
    {
        return fullPath.Contains($"{Path.DirectorySeparatorChar}.corpus{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
               || fullPath.Contains($"{Path.DirectorySeparatorChar}.git{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryParseLimit(string[] args, out int? limit, out string error)
    {
        limit = null;
        error = string.Empty;

        for (var i = 1; i < args.Length; i++)
        {
            var arg = args[i];
            if (!arg.Equals("--limit", StringComparison.OrdinalIgnoreCase))
            {
                error = $"Unknown option: {arg}";
                return false;
            }

            if (i + 1 >= args.Length)
            {
                error = "Missing value for --limit.";
                return false;
            }

            if (!int.TryParse(args[i + 1], out var parsedLimit) || parsedLimit <= 0)
            {
                error = "--limit must be a positive integer.";
                return false;
            }

            limit = parsedLimit;
            i++;
        }

        return true;
    }
}
