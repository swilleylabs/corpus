using Corpus.Core.Links;

namespace Corpus.Core.Tests;

public class LinkResolverTests
{
    private static GraphNote Note(string path, string title = "Untitled", string? id = null, params string[] aliases) =>
        new(path, title, id, aliases);

    [Theory]
    [InlineData("event-sourcing")]
    [InlineData("Event Sourcing")]
    [InlineData("event_sourcing")]
    [InlineData("Event Sourcing.md")]
    public void Resolve_FileName_IgnoresCaseSpacesAndExtension(string target)
    {
        var resolver = new LinkResolver([Note("Event Sourcing.md")]);

        var resolution = resolver.Resolve(target);

        Assert.Equal(LinkStatus.Resolved, resolution.Status);
        Assert.Equal("Event Sourcing.md", resolution.Path);
        Assert.Empty(resolution.Candidates);
    }

    [Fact]
    public void Resolve_Title_WhenNoFileNameMatches()
    {
        var resolver = new LinkResolver([Note("2024-01-01.md", "Event Sourcing")]);

        Assert.Equal("2024-01-01.md", resolver.Resolve("event-sourcing").Path);
    }

    [Fact]
    public void Resolve_Id()
    {
        var resolver = new LinkResolver([Note("a.md", id: "0f8e5c4a-1111-2222-3333-444455556666")]);

        Assert.Equal("a.md", resolver.Resolve("0F8E5C4A-1111-2222-3333-444455556666").Path);
    }

    [Fact]
    public void Resolve_Alias_BeatsFileNameAndTitle()
    {
        var resolver = new LinkResolver(
        [
            Note("es.md", "Something Else", null, "Event Sourcing"),
            Note("event-sourcing.md", "Event Sourcing")
        ]);

        Assert.Equal("es.md", resolver.Resolve("event sourcing").Path);
    }

    [Fact]
    public void Resolve_FileName_BeatsTitle()
    {
        var resolver = new LinkResolver(
        [
            Note("orleans.md", "Actors"),
            Note("notes.md", "Orleans")
        ]);

        Assert.Equal("orleans.md", resolver.Resolve("orleans").Path);
    }

    [Fact]
    public void Resolve_SameFileNameInTwoFolders_IsAmbiguous()
    {
        var resolver = new LinkResolver([Note("work/index.md"), Note("home/index.md")]);

        var resolution = resolver.Resolve("index");

        Assert.Equal(LinkStatus.Ambiguous, resolution.Status);
        Assert.Null(resolution.Path);
        Assert.Equal(["home/index.md", "work/index.md"], resolution.Candidates);
    }

    [Fact]
    public void Resolve_PathTarget_PicksOneFolder()
    {
        var resolver = new LinkResolver([Note("work/index.md"), Note("home/index.md")]);

        Assert.Equal("work/index.md", resolver.Resolve("Work/Index").Path);
    }

    [Fact]
    public void Resolve_BackslashPathTarget_IsNormalized()
    {
        var resolver = new LinkResolver([Note("work/index.md")]);

        Assert.Equal("work/index.md", resolver.Resolve(@"work\index").Path);
    }

    [Fact]
    public void Resolve_NoMatch_IsBroken()
    {
        var resolver = new LinkResolver([Note("a.md", "A")]);

        var resolution = resolver.Resolve("missing");

        Assert.Equal(LinkStatus.Broken, resolution.Status);
        Assert.Null(resolution.Path);
        Assert.Empty(resolution.Candidates);
    }

    [Theory]
    [InlineData("Event Sourcing", "event-sourcing")]
    [InlineData("  event--sourcing  ", "event-sourcing")]
    [InlineData("Event Sourcing (1)", "event-sourcing-1")]
    [InlineData("C# & .NET", "c-net")]
    [InlineData("", "")]
    public void NormalizeName(string input, string expected)
    {
        Assert.Equal(expected, LinkResolver.NormalizeName(input));
    }
}
