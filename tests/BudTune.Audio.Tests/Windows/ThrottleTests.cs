using BudTune.Audio.Windows;

namespace BudTune.Audio.Tests.Windows;

public class ThrottleTests
{
    [Fact]
    public async Task ManyQuickSubmits_ApplyRarely_AndEndOnTheLastValue()
    {
        var applied = new List<int>();
        using var t = new Throttle<int>(v => { lock (applied) applied.Add(v); }, TimeSpan.FromMilliseconds(100));

        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 1; i <= 50; i++)
        {
            t.Submit(i);
            await Task.Delay(4);
        }
        var maxApplies = (int)(sw.ElapsedMilliseconds / 100) + 2; // one per interval + leading + trailing
        await Task.Delay(300);

        lock (applied)
        {
            Assert.InRange(applied.Count, 1, maxApplies);
            Assert.True(applied.Count < 50);
            Assert.Equal(50, applied[^1]);
        }
    }

    [Fact]
    public async Task SingleSubmit_AppliesPromptly()
    {
        var done = new TaskCompletionSource<int>();
        using var t = new Throttle<int>(v => done.TrySetResult(v), TimeSpan.FromMilliseconds(100));
        t.Submit(7);
        Assert.Equal(7, await done.Task.WaitAsync(TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public async Task ApplyException_IsReported_AndThrottleKeepsWorking()
    {
        var errors = new List<Exception>();
        var ok = new TaskCompletionSource<int>();
        using var t = new Throttle<int>(v => { if (v == 1) throw new IOException("locked"); ok.TrySetResult(v); },
            TimeSpan.FromMilliseconds(20), e => { lock (errors) errors.Add(e); });
        t.Submit(1);
        await Task.Delay(100);
        t.Submit(2);
        Assert.Equal(2, await ok.Task.WaitAsync(TimeSpan.FromSeconds(1)));
        lock (errors) Assert.Single(errors);
    }

    [Fact]
    public void Dispose_AppliesThePendingValue()
    {
        var applied = new List<int>();
        var t = new Throttle<int>(v => { lock (applied) applied.Add(v); }, TimeSpan.FromSeconds(10));
        t.Submit(1);
        t.Submit(2); // still waiting when the throttle is disposed
        t.Dispose();
        lock (applied) Assert.Equal(2, Assert.IsType<List<int>>(applied)[^1]);
    }
}
