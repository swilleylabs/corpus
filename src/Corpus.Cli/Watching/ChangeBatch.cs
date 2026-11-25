namespace Corpus.Cli.Watching;

/// <summary>
/// Groups bursts of file events into one indexing pass. A pass is due once changes
/// have been quiet for <c>quietPeriod</c>, or <c>maxWait</c> after the first change
/// if they never stop. Times are passed in, so this is deterministic to test.
/// Thread-safe: file events record from watcher threads while the loop checks.
/// </summary>
public sealed class ChangeBatch(TimeSpan quietPeriod, TimeSpan maxWait)
{
    public static readonly TimeSpan DefaultQuietPeriod = TimeSpan.FromMilliseconds(300);
    public static readonly TimeSpan DefaultMaxWait = TimeSpan.FromSeconds(2);

    private readonly object _lock = new();
    private DateTime? _first;
    private DateTime? _last;

    public ChangeBatch() : this(DefaultQuietPeriod, DefaultMaxWait)
    {
    }

    public bool HasPending
    {
        get { lock (_lock) return _first is not null; }
    }

    public void Record(DateTime now)
    {
        lock (_lock)
        {
            _first ??= now;
            _last = now;
        }
    }

    /// <summary>True, and clears the batch, if a pass should run now.</summary>
    public bool TakeIfDue(DateTime now)
    {
        lock (_lock)
        {
            if (_first is null || _last is null)
                return false;

            var due = now - _last.Value >= quietPeriod || now - _first.Value >= maxWait;
            if (due)
                _first = _last = null;

            return due;
        }
    }

    /// <summary>Clears the batch regardless of timing, e.g. when stopping. True if anything was pending.</summary>
    public bool TakeAll()
    {
        lock (_lock)
        {
            var pending = _first is not null;
            _first = _last = null;
            return pending;
        }
    }
}
