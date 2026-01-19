using Corpus.Core;

namespace Corpus.Application.Commands;

public class NewCommand(IMarkdownParser markdownParser) : ICommand
{
    public bool Use(string command)
    {
        return command.Equals("new", StringComparison.CurrentCultureIgnoreCase);
    }

    public int Execute(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine("Usage:");
            Console.Error.WriteLine("  corpus new <type> \"title\"");
            Console.Error.WriteLine("  corpus new \"title\"   (defaults to note)");
            return 2;
        }

        try
        {
            var root = Directory.GetCurrentDirectory();
            var corpusDir = Path.Combine(root, Constants.CorpusDirName);

            if (!Directory.Exists(corpusDir))
            {
                Console.Error.WriteLine("No .corpus directory found. Run `corpus init` first.");
                return 3;
            }

            // var editor = ReadDefaultEditor(Path.Combine(corpusDir, ConfigFileName));
            // if (string.IsNullOrWhiteSpace(editor))
            // {
            //     Console.Error.WriteLine("No default_editor configured in .corpus/config.toml");
            //     return 9;
            // }

            // Determine type + title
            string type;
            string title;

            var first = args[0].Trim();
            if (IsKnownType(first))
            {
                type = first.ToLowerInvariant();
                title = string.Join(" ", args.Skip(1)).Trim();
            }
            else
            {
                type = "note";
                title = string.Join(" ", args).Trim();
            }

            // Special case: log with no title -> date-based
            if (type == "log" && string.IsNullOrWhiteSpace(title))
            {
                title = DateTime.Today.ToString("yyyy-MM-dd");
            }

            if (string.IsNullOrWhiteSpace(title))
            {
                Console.Error.WriteLine("Title is required (except `corpus new log`).");
                return 2;
            }

            // var folder = TypeToFolder(type);
            // var dirPath = Path.Combine(root, folder);
            // Directory.CreateDirectory(dirPath);
            //
            // var slug = type == "log"
            //     ? SlugifyDateFirst(title)
            //     : Slugify(title);

            var fileName = $"{title}.md";
            var fullPath = Path.Combine(root, fileName);
            var relPath = Path.GetRelativePath(root, fullPath);

            if (File.Exists(fullPath))
            {
                Console.Error.WriteLine($"File already exists: {relPath}");
                return 10;
            }

            var content = new NoteContent(new NoteMeta
            {
                Type = type,
                CreatedAt = DateTime.Now
            }, $"# {title}", markdownParser);
            File.WriteAllText(fullPath, content.Value);

            Console.WriteLine($"Created {relPath}");
            //StartEditor(editor!, fullPath);

            return 0;
        }
        catch (UnauthorizedAccessException ex)
        {
            Console.Error.WriteLine($"Permission denied: {ex.Message}");
            return 5;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"New failed: {ex.Message}");
            return 1;
        }
    }
    
    private static bool IsKnownType(string type)
    {
        // TODO: make configurable
        return type.Equals("note", StringComparison.OrdinalIgnoreCase)
               || type.Equals("journal", StringComparison.OrdinalIgnoreCase)
               || type.Equals("page", StringComparison.OrdinalIgnoreCase);
    }
}