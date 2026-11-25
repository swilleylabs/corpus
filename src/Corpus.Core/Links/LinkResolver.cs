namespace Corpus.Core.Links;

public sealed record LinkResolution(LinkStatus Status, string? Path, IReadOnlyList<string> Candidates)
{
    public static readonly LinkResolution Broken = new(LinkStatus.Broken, null, []);
}

/// <summary>
/// Resolves a link target to a note. Rules are checked in order and the first
/// rule with any match wins: stable id, alias, path or filename, title.
/// More than one match under the winning rule is ambiguous; Corpus never guesses.
/// </summary>
public sealed class LinkResolver
{
    private readonly Dictionary<string, List<string>> _byId = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<string>> _byAlias = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<string>> _byPath = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<string>> _byFileName = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<string>> _byTitle = new(StringComparer.Ordinal);

    public LinkResolver(IEnumerable<GraphNote> notes)
    {
        foreach (var note in notes)
        {
            if (!string.IsNullOrWhiteSpace(note.Id))
                Add(_byId, note.Id.Trim(), note.Path);

            foreach (var alias in note.Aliases)
                Add(_byAlias, NormalizeName(alias), note.Path);

            var withoutExtension = StripMarkdownExtension(note.Path);
            Add(_byPath, NormalizePathKey(withoutExtension), note.Path);
            Add(_byFileName, NormalizeName(withoutExtension.Split('/')[^1]), note.Path);
            Add(_byTitle, NormalizeName(note.Title), note.Path);
        }
    }

    public LinkResolution Resolve(string target)
    {
        target = target.Trim();
        if (target.Length == 0)
            return LinkResolution.Broken;

        var withoutExtension = StripMarkdownExtension(LinkGraph.NormalizePath(target));
        var name = NormalizeName(withoutExtension);

        var fileRule = withoutExtension.Contains('/')
            ? Lookup(_byPath, NormalizePathKey(withoutExtension))
            : Lookup(_byFileName, name);

        var matches = Lookup(_byId, target)
                      ?? Lookup(_byAlias, name)
                      ?? fileRule
                      ?? Lookup(_byTitle, name);

        if (matches is null)
            return LinkResolution.Broken;

        var candidates = matches
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return candidates.Count == 1
            ? new LinkResolution(LinkStatus.Resolved, candidates[0], [])
            : new LinkResolution(LinkStatus.Ambiguous, null, candidates);
    }

    /// <summary>"Event Sourcing", "event-sourcing" and "event_sourcing" all become "event-sourcing".</summary>
    public static string NormalizeName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var chars = new List<char>(value.Length);
        var pendingDash = false;
        foreach (var c in value.Trim())
        {
            if (char.IsLetterOrDigit(c))
            {
                if (pendingDash && chars.Count > 0)
                    chars.Add('-');
                pendingDash = false;
                chars.Add(char.ToLowerInvariant(c));
            }
            else if (c is ' ' or '-' or '_')
            {
                pendingDash = true;
            }
        }

        return new string(chars.ToArray());
    }

    private static string NormalizePathKey(string path) =>
        string.Join('/', path.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(NormalizeName));

    private static string StripMarkdownExtension(string path) =>
        path.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? path[..^3] : path;

    private static List<string>? Lookup(Dictionary<string, List<string>> index, string key) =>
        key.Length > 0 && index.TryGetValue(key, out var paths) ? paths : null;

    private static void Add(Dictionary<string, List<string>> index, string key, string path)
    {
        if (key.Length == 0)
            return;

        if (!index.TryGetValue(key, out var paths))
            index[key] = paths = [];

        paths.Add(path);
    }
}
