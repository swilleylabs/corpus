using Corpus.Cli.Watching;

namespace Corpus.Cli.Tests;

public class ChangeBatchTests
{
    private static readonly DateTime T0 = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(2);

    private static DateTime At(int milliseconds) => T0.AddMilliseconds(milliseconds);

    [Fact]
    public void NothingRecorded_IsNeverDue()
    {
        var batch = new ChangeBatch(Quiet, MaxWait);

        Assert.False(batch.HasPending);
        Assert.False(batch.TakeIfDue(At(10_000)));
        Assert.False(batch.TakeAll());
    }

    [Fact]
    public void DueAfterQuietPeriod_ThenCleared()
    {
        var batch = new ChangeBatch(Quiet, MaxWait);
        batch.Record(At(0));

        Assert.False(batch.TakeIfDue(At(299)));
        Assert.True(batch.HasPending);
        Assert.True(batch.TakeIfDue(At(300)));
        Assert.False(batch.HasPending);
        Assert.False(batch.TakeIfDue(At(1_000)));
    }

    [Fact]
    public void BurstOfEvents_RunsOncePassAfterTheLastOne()
    {
        var batch = new ChangeBatch(Quiet, MaxWait);
        foreach (var ms in new[] { 0, 50, 120, 200 })
            batch.Record(At(ms));

        Assert.False(batch.TakeIfDue(At(450)));
        Assert.True(batch.TakeIfDue(At(500)));
    }

    [Fact]
    public void ContinuousChanges_StillRunAtMaxWait()
    {
        var batch = new ChangeBatch(Quiet, MaxWait);
        for (var ms = 0; ms < 1_900; ms += 100)
        {
            batch.Record(At(ms));
            Assert.False(batch.TakeIfDue(At(ms + 50)));
        }

        batch.Record(At(1_950));
        Assert.True(batch.TakeIfDue(At(2_000)));
    }

    [Fact]
    public void NewBatchStartsFreshAfterAPass()
    {
        var batch = new ChangeBatch(Quiet, MaxWait);
        batch.Record(At(0));
        Assert.True(batch.TakeIfDue(At(2_000)));

        batch.Record(At(2_100));
        // Max wait counts from the new batch's first change, not the old one.
        Assert.False(batch.TakeIfDue(At(2_200)));
        Assert.True(batch.TakeIfDue(At(2_400)));
    }

    [Fact]
    public void TakeAll_ClearsRegardlessOfTiming()
    {
        var batch = new ChangeBatch(Quiet, MaxWait);
        batch.Record(At(0));

        Assert.True(batch.TakeAll());
        Assert.False(batch.HasPending);
    }

    [Fact]
    public void Defaults_Are300msQuietAnd2sMax()
    {
        Assert.Equal(TimeSpan.FromMilliseconds(300), ChangeBatch.DefaultQuietPeriod);
        Assert.Equal(TimeSpan.FromSeconds(2), ChangeBatch.DefaultMaxWait);
    }
}
