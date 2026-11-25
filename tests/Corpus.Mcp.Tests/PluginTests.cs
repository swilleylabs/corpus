using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using ModelContextProtocol.Server;
using YamlDotNet.Serialization;

namespace Corpus.Mcp.Tests;

/// <summary>
/// Checks the Claude Code plugin in plugins/corpus against the documented plugin and
/// skill rules, and against the MCP server it depends on, so a renamed tool or a
/// malformed skill fails the build instead of failing silently in Claude Code.
/// </summary>
public partial class PluginTests
{
    private static readonly string RepoRoot = FindRepoRoot();
    private static readonly string PluginRoot = Path.Combine(RepoRoot, "plugins", "corpus");
    private static readonly string SkillsRoot = Path.Combine(PluginRoot, "skills");

    // Skills that only read: everything they pre-approve must be a read-only corpus tool.
    private static readonly string[] ReadOnlySkills = ["ask", "health", "suggest-links"];

    private static List<string> SkillNames() =>
        Directory.GetDirectories(SkillsRoot).Select(d => Path.GetFileName(d)!).Order(StringComparer.Ordinal).ToList();

    public static TheoryData<string> Skills() => new(SkillNames());

    [Fact]
    public void Plugin_HasTheExpectedSkills()
    {
        Assert.Equal(["ask", "capture", "health", "suggest-links"], SkillNames());
    }

    [Fact]
    public void Marketplace_PointsAtThePlugin()
    {
        using var marketplace = ReadJson(Path.Combine(RepoRoot, ".claude-plugin", "marketplace.json"));
        var root = marketplace.RootElement;

        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("name").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("owner").GetProperty("name").GetString()));

        var entry = Assert.Single(root.GetProperty("plugins").EnumerateArray());
        var source = entry.GetProperty("source").GetString()!;
        Assert.StartsWith("./", source);
        Assert.DoesNotContain("..", source);
        Assert.Equal(Path.GetFullPath(PluginRoot), Path.GetFullPath(Path.Combine(RepoRoot, source)));

        // The docs recommend the marketplace entry name and the manifest name match.
        using var manifest = ReadJson(Path.Combine(PluginRoot, ".claude-plugin", "plugin.json"));
        Assert.Equal(manifest.RootElement.GetProperty("name").GetString(), entry.GetProperty("name").GetString());
    }

    [Fact]
    public void Manifest_IsValid_AndAloneInItsFolder()
    {
        var manifestDir = Path.Combine(PluginRoot, ".claude-plugin");
        Assert.Equal(["plugin.json"], Directory.GetFileSystemEntries(manifestDir).Select(Path.GetFileName));

        using var manifest = ReadJson(Path.Combine(manifestDir, "plugin.json"));
        Assert.Matches(KebabCase(), manifest.RootElement.GetProperty("name").GetString()!);
        Assert.False(string.IsNullOrWhiteSpace(manifest.RootElement.GetProperty("description").GetString()));
    }

    [Theory]
    [MemberData(nameof(Skills))]
    public void Skill_FrontMatterFollowsTheRules(string skill)
    {
        var (frontMatter, body, lineCount) = ReadSkill(skill);

        Assert.Equal(skill, frontMatter["name"]);
        Assert.Matches(KebabCase(), skill);

        var description = frontMatter["description"];
        Assert.False(string.IsNullOrWhiteSpace(description));
        Assert.True(description.Length <= 1536, $"{skill}: description is {description.Length} characters");
        Assert.DoesNotContain('<', description);
        Assert.DoesNotContain('>', description);

        Assert.False(string.IsNullOrWhiteSpace(body));
        Assert.True(lineCount < 500, $"{skill}: SKILL.md is {lineCount} lines");
    }

    [Theory]
    [MemberData(nameof(Skills))]
    public void Skill_OnlyNamesCorpusToolsThatExist(string skill)
    {
        var text = File.ReadAllText(SkillPath(skill));
        var serverTools = ServerToolNames();

        var named = CorpusToolReference().Matches(text).Select(m => m.Groups["tool"].Value).Distinct().ToList();
        Assert.NotEmpty(named);
        Assert.All(named, tool => Assert.Contains(tool, serverTools));
    }

    [Theory]
    [MemberData(nameof(Skills))]
    public void Skill_PreApprovesOnlyReadOnlyCorpusTools(string skill)
    {
        var (frontMatter, _, _) = ReadSkill(skill);
        var allowed = frontMatter.GetValueOrDefault("allowed-tools", "")
            .Split([' ', ','], StringSplitOptions.RemoveEmptyEntries);

        // Writing files (capture) and editing notes (suggest-links) must still prompt the user.
        Assert.All(allowed, tool => Assert.StartsWith("mcp__corpus__", tool));

        var readOnlyTools = ServerToolNames(readOnlyOnly: true);
        Assert.All(allowed, tool => Assert.Contains(tool["mcp__corpus__".Length..], readOnlyTools));

        if (ReadOnlySkills.Contains(skill))
            Assert.NotEmpty(allowed);
    }

    [Fact]
    public void Readme_ListsEverySkill()
    {
        var readme = File.ReadAllText(Path.Combine(PluginRoot, "README.md"));

        Assert.All(SkillNames(), skill => Assert.Contains($"`/corpus:{skill}`", readme));
    }

    private static HashSet<string> ServerToolNames(bool readOnlyOnly = false) =>
        typeof(CorpusTools).GetMethods()
            .Select(m => m.GetCustomAttribute<McpServerToolAttribute>())
            .Where(a => a is not null && (!readOnlyOnly || a.ReadOnly))
            .Select(a => a!.Name!)
            .ToHashSet();

    private static (Dictionary<string, string> FrontMatter, string Body, int LineCount) ReadSkill(string skill)
    {
        var text = File.ReadAllText(SkillPath(skill)).ReplaceLineEndings("\n");
        Assert.StartsWith("---\n", text); // the opening --- must be the first line

        var end = text.IndexOf("\n---\n", 4, StringComparison.Ordinal);
        Assert.True(end > 0, $"{skill}: front matter is not closed");

        var yaml = text[4..end];
        var frontMatter = new DeserializerBuilder().Build().Deserialize<Dictionary<string, string>>(yaml);
        return (frontMatter, text[(end + 5)..], text.Split('\n').Length);
    }

    private static string SkillPath(string skill) => Path.Combine(SkillsRoot, skill, "SKILL.md");

    private static JsonDocument ReadJson(string path) => JsonDocument.Parse(File.ReadAllText(path));

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "corpus.slnx")))
            dir = dir.Parent;

        return dir?.FullName ?? throw new InvalidOperationException("Could not find the repository root (corpus.slnx).");
    }

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex KebabCase();

    [GeneratedRegex(@"mcp__corpus__(?<tool>[a-z_]+)")]
    private static partial Regex CorpusToolReference();
}
