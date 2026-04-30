using Corpus.Core;
using Corpus.Core.IO;

namespace Corpus.Cli.Commands;

public class NewCommand(
    IConsole console,
    IFileSystem fileSystem,
    ICorpusEngine engine,
    IMarkdownParser markdownParser) : ICommand
{
    public bool Use(string command)
    {
        return command.Equals("new", StringComparison.CurrentCultureIgnoreCase);
    }

    public int Execute(string[] args)
    {
        switch (args.Length)
        {
            case 1:
                return Create("Untitled");
            case 2:
                return Create(args[1]);
        }

        console.WriteLineError("Usage: corpus new");
        console.WriteLineError("Usage: corpus new \"Title\"");

        return 1;
    }

    private int Create(string title)
    {
        var findResult = fileSystem.FindCorpusRoot(Directory.GetCurrentDirectory());
        if (findResult is null)
        {
            console.WriteLineError("No .corpus directory found.");
            return 3;
        }

        string fileName;
        var version = 0;

        do
        {
            fileName = DetermineFileNameOnConflict(title, version);
            version++;
        } while (File.Exists(fileName));

        var filePath = Path.Combine(Directory.GetCurrentDirectory(), fileName);
        var meta = new DocumentMeta();
        var fullMarkdown = markdownParser.Serialize(meta, $"# {title}");
        var document = new CorpusDocument(filePath, new CorpusDocumentContent(fullMarkdown, markdownParser));

        File.WriteAllText(filePath, document.Content.Value);
        engine.Index(document, findResult.IndexDir.Path);

        return 0;
    }

    private static string GetSafeFileName(string title, string extension)
    {
        var fileName = $"{string.Join(" ", title.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries))}";
        if (!string.IsNullOrWhiteSpace(extension))
        {
            fileName = $"{fileName}.{extension}";
        }

        return fileName;
    }

    private static string DetermineFileNameOnConflict(string title, int version)
    {
        if (version == 0)
        {
            return GetSafeFileName(title, "md");
        }

        var fileName = GetSafeFileName(title, "");
        fileName = $"{fileName} ({version}).md";
        return fileName;
    }
}
