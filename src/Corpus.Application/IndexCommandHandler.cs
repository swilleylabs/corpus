namespace Corpus.Application;

public class IndexCommandHandler
{

}

public sealed class Result<T>
{
    public bool Success { get; }
    public string? ErrorMessage { get; }
    public T Value { get; }

    public Result(T value)
    {
        Value = value;
    }
}
