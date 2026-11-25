using Corpus.Cli.Commands;
using Corpus.Core.IO;
using NSubstitute;

namespace Corpus.Cli.Tests;

public class McpCommandTests
{
    [Theory]
    [InlineData("mcp")]
    [InlineData("MCP")]
    public void Use_ReturnsTrue_ForMcpCommand(string command)
    {
        Assert.True(new McpCommand(Substitute.For<IFileSystem>(), TextWriter.Null).Use(command));
    }

    [Theory]
    [InlineData("mcp", "--bogus")]
    [InlineData("mcp", "--root")]
    [InlineData("mcp", "--root", "a", "--root", "b")]
    [InlineData("mcp", "extra")]
    public void Execute_BadArguments_PrintsUsageToStderr(params string[] args)
    {
        var error = new StringWriter();
        var fileSystem = Substitute.For<IFileSystem>();

        var result = new McpCommand(fileSystem, error).Execute(args);

        Assert.Equal(2, result);
        Assert.Contains("Usage: corpus mcp", error.ToString());
        fileSystem.DidNotReceive().FindCorpusRoot(Arg.Any<string>());
    }

    [Fact]
    public void Execute_RootFolderMissing_ReturnsTwo()
    {
        var error = new StringWriter();
        var fileSystem = Substitute.For<IFileSystem>();
        fileSystem.DirectoryExists(Arg.Any<string>()).Returns(false);

        var result = new McpCommand(fileSystem, error).Execute(["mcp", "--root", "/no/such/folder"]);

        Assert.Equal(2, result);
        Assert.Contains("folder not found", error.ToString());
    }

    [Fact]
    public void Execute_NoCorpus_ReturnsThreeWithoutStartingServer()
    {
        var error = new StringWriter();
        var fileSystem = Substitute.For<IFileSystem>();
        fileSystem.GetCurrentDirectory().Returns("/somewhere");
        fileSystem.FindCorpusRoot("/somewhere").Returns((CorpusPathFindResult?)null);

        var result = new McpCommand(fileSystem, error).Execute(["mcp"]);

        Assert.Equal(3, result);
        Assert.Contains("no .corpus directory found from /somewhere", error.ToString());
    }

    [Fact]
    public void Execute_Root_ExpandsHomeDirectory()
    {
        var error = new StringWriter();
        var fileSystem = Substitute.For<IFileSystem>();
        fileSystem.DirectoryExists(Arg.Any<string>()).Returns(true);
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        new McpCommand(fileSystem, error).Execute(["mcp", "--root", "~/notes"]);

        fileSystem.Received(1).FindCorpusRoot(Path.Combine(home, "notes"));
    }
}
