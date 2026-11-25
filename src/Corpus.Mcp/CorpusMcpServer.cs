using Corpus.Core;
using Corpus.Core.IO;
using Corpus.Engine.Lucene;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;

namespace Corpus.Mcp;

public static class CorpusMcpServer
{
    public const string ServerName = "corpus";

    internal const string Instructions =
        "Tools for reading the user's personal knowledge corpus: a folder of markdown notes " +
        "linked with [[wiki links]]. All tools are read-only. Start with search (keyword-based, so " +
        "try several phrasings) or list_notes, open notes with read_note, and follow links and " +
        "backlinks to find related notes. When you answer from notes, cite their paths. corpus_info " +
        "gives the corpus folder, link health, and whether the index is out of date.";

    /// <summary>
    /// Runs a stdio MCP server for one corpus until the client disconnects.
    /// stdout carries the protocol, so all logging goes to stderr.
    /// </summary>
    public static async Task RunAsync(CorpusPathFindResult corpus, CancellationToken cancellationToken = default)
    {
        var builder = Host.CreateEmptyApplicationBuilder(settings: null);

        builder.Logging.ClearProviders();
        builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
        builder.Logging.SetMinimumLevel(LogLevel.Warning);

        builder.Services.AddSingleton(corpus);
        builder.Services.AddSingleton<IFileSystem, FileSystem>();
        builder.Services.AddSingleton<IMarkdownParser, MarkdownParser>();
        builder.Services.AddSingleton<ICorpusEngine, LuceneEngine>();

        builder.Services
            .AddMcpServer(options =>
            {
                options.ServerInfo = new Implementation
                {
                    Name = ServerName,
                    Title = "Corpus",
                    Version = typeof(CorpusMcpServer).Assembly.GetName().Version?.ToString(3) ?? "0.0.0"
                };
                options.ServerInstructions = Instructions;
            })
            .WithStdioServerTransport()
            .WithTools<CorpusTools>();

        await builder.Build().RunAsync(cancellationToken);
    }
}
