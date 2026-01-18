using Corpus.Application.Commands;

namespace Corpus.Application;

public interface ICommandParser
{
    int Parse(string[] args);
}

public class CommandParser(IEnumerable<ICommand> commands) : ICommandParser
{
    public int Parse(string[] args)
    {
        if (args.Length == 0)
        {
            return 0;
        }
        
        var command = commands.SingleOrDefault(c => c.Use(args[0]));
        return command?.Execute(args) ?? 0;
    }
}