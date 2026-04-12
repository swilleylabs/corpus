namespace Corpus.Application.Commands;

public interface ICommand
{
    bool Use(string command);
    int Execute(string[] args);
}