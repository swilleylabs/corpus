using System.Text.Json;
using Corpus.Core.IO;

namespace Corpus.Core.Links;

/// <summary>Reads and writes the link graph as JSON inside the index directory.</summary>
public sealed class LinkGraphStore(IFileSystem fileSystem)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    public string GetPath(string indexPath) => fileSystem.PathCombine(indexPath, Constants.GraphFileName);

    /// <summary>Atomic, so readers like the MCP server never load a half-written graph while `watch` saves.</summary>
    public void Save(LinkGraph graph, string indexPath) =>
        fileSystem.WriteAllTextAtomic(GetPath(indexPath), JsonSerializer.Serialize(graph, JsonOptions));

    /// <summary>Returns null when no graph exists or it was written by an incompatible version.</summary>
    public LinkGraph? Load(string indexPath)
    {
        var path = GetPath(indexPath);
        if (!fileSystem.FileExists(path))
            return null;

        var graph = JsonSerializer.Deserialize<LinkGraph>(fileSystem.ReadAllText(path), JsonOptions);
        return graph?.Version == LinkGraph.CurrentVersion ? graph : null;
    }
}
