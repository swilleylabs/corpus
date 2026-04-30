using Spectre.Console;

namespace Corpus.Core.IO;

public interface IConsole
{
    void WriteLine(string message);
    void WriteLineError(string message);
    void WriteLineSuccess(string message);
    void WriteLineWarning(string message);
    void WriteLineInfo(string message);
    // Add Spectre-specific methods as needed
    void MarkupLine(string markup); // e.g., [bold red]Error[/] format
}

public class Console : IConsole
{
    public void WriteLine(string message) => AnsiConsole.WriteLine(message);

    public void WriteLineError(string message) =>
        AnsiConsole.MarkupLine($"[bold red]Error:[/] {message}");

    public void WriteLineSuccess(string message) =>
        AnsiConsole.MarkupLine($"[bold green]✓[/] {message}");

    public void WriteLineWarning(string message) =>
        AnsiConsole.MarkupLine($"[bold yellow]Warning:[/] {message}");

    public void WriteLineInfo(string message) =>
        AnsiConsole.MarkupLine($"[bold blue]Info:[/] {message}");

    public void MarkupLine(string markup) => AnsiConsole.MarkupLine(markup);
}
