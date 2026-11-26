using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Corpus.Mcp.Tests;

/// <summary>
/// Starts the real `corpus mcp` process and talks to it with the SDK's MCP client,
/// the same way Claude Code or Claude Desktop would.
/// </summary>
public sealed class StdioServerTests : IAsyncLifetime
{
    private readonly TestCorpus _corpus = TestCorpus.Sample();
    private McpClient _client = null!;

    public async Task InitializeAsync()
    {
        var cliPath = Path.Combine(AppContext.BaseDirectory, "corpus.dll");
        Assert.True(File.Exists(cliPath), $"CLI not found at {cliPath}");

        var transport = new StdioClientTransport(new StdioClientTransportOptions
        {
            Name = "corpus",
            Command = "dotnet",
            Arguments = [cliPath, "mcp", "--root", _corpus.Root],
            // Start somewhere else on purpose: clients launch servers from arbitrary folders.
            WorkingDirectory = Path.GetTempPath()
        });

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        _client = await McpClient.CreateAsync(transport, cancellationToken: timeout.Token);
    }

    public async Task DisposeAsync()
    {
        await _client.DisposeAsync();
        _corpus.Dispose();
    }

    [Fact]
    public async Task Server_ListsReadOnlyTools()
    {
        var tools = await _client.ListToolsAsync();

        Assert.Equal(
            ["backlinks", "corpus_info", "links", "list_notes", "read_note", "related_notes", "search"],
            tools.Select(t => t.Name).Order());

        Assert.All(tools, tool =>
        {
            var annotations = tool.ProtocolTool.Annotations;
            Assert.NotNull(annotations);
            Assert.True(annotations.ReadOnlyHint);
            Assert.False(annotations.DestructiveHint);
            Assert.False(annotations.OpenWorldHint);
            Assert.False(string.IsNullOrWhiteSpace(tool.Description));
        });
    }

    [Fact]
    public async Task Server_ReportsItsNameAndInstructions()
    {
        Assert.NotNull(_client.ServerInfo);
        Assert.Equal(CorpusMcpServer.ServerName, _client.ServerInfo.Name);
        Assert.Equal(CorpusMcpServer.Instructions, _client.ServerInstructions);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Search_ReturnsStructuredJson()
    {
        var result = await _client.CallToolAsync("search", new Dictionary<string, object?> { ["query"] = "events" });

        Assert.NotEqual(true, result.IsError);
        using var json = JsonDocument.Parse(Text(result));
        var match = json.RootElement.GetProperty("matches")[0];
        Assert.Equal("Event Sourcing.md", match.GetProperty("path").GetString());
        Assert.Equal(2, match.GetProperty("backlinkCount").GetInt32());
    }

    [Fact]
    public async Task ReadNote_ReturnsMarkdown()
    {
        var result = await _client.CallToolAsync("read_note", new Dictionary<string, object?> { ["note"] = "Actors" });

        Assert.NotEqual(true, result.IsError);
        using var json = JsonDocument.Parse(Text(result));
        Assert.Equal("orleans.md", json.RootElement.GetProperty("path").GetString());
        Assert.StartsWith("# Orleans", json.RootElement.GetProperty("markdown").GetString());
    }

    [Fact]
    public async Task UnknownNote_IsAToolErrorWithAHelpfulMessage()
    {
        var result = await _client.CallToolAsync("read_note", new Dictionary<string, object?> { ["note"] = "nope" });

        Assert.True(result.IsError);
        Assert.Contains("No note found for \"nope\"", Text(result));
    }

    private static string Text(CallToolResult result) =>
        string.Concat(result.Content.OfType<TextContentBlock>().Select(b => b.Text));
}
