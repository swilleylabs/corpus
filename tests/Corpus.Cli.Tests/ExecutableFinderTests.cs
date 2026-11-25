using Corpus.Cli.Commands;

namespace Corpus.Cli.Tests;

public class ExecutableFinderTests
{
    private static readonly string Bin1 = Path.Combine(Path.GetTempPath(), "bin1");
    private static readonly string Bin2 = Path.Combine(Path.GetTempPath(), "bin2");
    private static readonly string PathVariable = string.Join(Path.PathSeparator, Bin1, Bin2);

    [Fact]
    public void BareName_IsFoundInAnyPathFolder()
    {
        var existing = new HashSet<string> { Path.Combine(Bin2, "code") };

        Assert.True(ExecutableFinder.Exists("code", PathVariable, null, existing.Contains));
        Assert.False(ExecutableFinder.Exists("vim", PathVariable, null, existing.Contains));
    }

    [Fact]
    public void BareName_TriesPathExtExtensions()
    {
        var existing = new HashSet<string> { Path.Combine(Bin1, "code.cmd") };

        Assert.True(ExecutableFinder.Exists("code", PathVariable, ".EXE;.cmd", existing.Contains));
        Assert.False(ExecutableFinder.Exists("code", PathVariable, null, existing.Contains));
    }

    [Fact]
    public void PathToAFile_MustExist()
    {
        var editor = Path.Combine(Path.GetTempPath(), "Apps", "editor");
        var existing = new HashSet<string> { editor };

        Assert.True(ExecutableFinder.Exists(editor, "", null, existing.Contains));
        Assert.False(ExecutableFinder.Exists(editor + "2", PathVariable, null, existing.Contains));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Blank_IsNotFound(string command)
    {
        Assert.False(ExecutableFinder.Exists(command, PathVariable, null, _ => true));
    }

    [Fact]
    public void NoPath_FindsNothing()
    {
        Assert.False(ExecutableFinder.Exists("code", null, null, _ => true));
    }
}
