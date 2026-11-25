using Corpus.Core.IO;

namespace Corpus.Core.Tests;

public sealed class CorpusConfigTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"corpus-config-{Guid.NewGuid():N}.toml");

    public void Dispose() => File.Delete(_path);

    [Theory]
    [InlineData("default_editor = \"code\"\n", "code")]
    [InlineData("# Corpus configuration\n\n  default_editor=nvim  \n", "nvim")]
    [InlineData("default_editor = \"/Applications/My Editor.app/editor\"\n", "/Applications/My Editor.app/editor")]
    [InlineData("# default_editor = \"code\"\n", null)]
    [InlineData("default_editor = \"\"\n", null)]
    [InlineData("other = \"x\"\n", null)]
    public void ReadDefaultEditor(string toml, string? expected)
    {
        File.WriteAllText(_path, toml);

        Assert.Equal(expected, CorpusConfig.ReadDefaultEditor(new FileSystem(), _path));
    }

    [Fact]
    public void ReadDefaultEditor_MissingFile_IsNull()
    {
        Assert.Null(CorpusConfig.ReadDefaultEditor(new FileSystem(), _path));
    }
}
