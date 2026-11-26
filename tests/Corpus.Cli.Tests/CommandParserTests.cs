using Corpus.Cli.Commands;
using Corpus.Core.IO;
using NSubstitute;

namespace Corpus.Cli.Tests;

public class CommandParserTests
{
    [Theory]
    [InlineData]
    [InlineData("help")]
    [InlineData("--help")]
    [InlineData("-h")]
    public void Help_PrintsUsageAndReturnsZero(params string[] args)
    {
        var console = Substitute.For<IConsole>();
        var command = Substitute.For<ICommand>();

        var result = new CommandParser([command], console).Parse(args);

        Assert.Equal(0, result);
        console.Received(1).WriteLine(CommandParser.HelpText);
        command.DidNotReceive().Execute(Arg.Any<string[]>());
    }

    [Fact]
    public void HelpText_ListsEveryCommand()
    {
        foreach (var name in new[] { "init", "new", "index", "search", "open", "links", "backlinks", "related", "watch", "doctor", "stats", "site", "mcp" })
            Assert.Contains($"\n  {name} ", CommandParser.HelpText.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Version_PrintsTheVersionWithoutBuildMetadata()
    {
        var console = Substitute.For<IConsole>();

        var result = new CommandParser([], console).Parse(["--version"]);

        Assert.Equal(0, result);
        console.Received(1).WriteLine(Arg.Is<string>(s => s.StartsWith("corpus ") && !s.Contains('+')));
        Assert.Matches(@"^\d+\.\d+\.\d+", CommandParser.Version);
    }

    [Fact]
    public void UnknownCommand_IsAnErrorWithExitTwo()
    {
        var console = Substitute.For<IConsole>();

        var result = new CommandParser([Substitute.For<ICommand>()], console).Parse(["bogus", "x"]);

        Assert.Equal(2, result);
        console.Received(1).WriteLineError("Unknown command \"bogus\". Run `corpus help` to see the commands.");
    }

    [Fact]
    public void KnownCommand_RunsWithAllArguments()
    {
        var console = Substitute.For<IConsole>();
        var other = Substitute.For<ICommand>();
        var search = Substitute.For<ICommand>();
        search.Use("search").Returns(true);
        search.Execute(Arg.Any<string[]>()).Returns(7);

        var result = new CommandParser([other, search], console).Parse(["search", "event", "--explain"]);

        Assert.Equal(7, result);
        search.Received(1).Execute(Arg.Is<string[]>(a => a.SequenceEqual(new[] { "search", "event", "--explain" })));
        other.DidNotReceive().Execute(Arg.Any<string[]>());
    }
}
