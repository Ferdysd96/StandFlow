using StandFlow.Infrastructure.Platform;

namespace StandFlow.Tests.Infrastructure;

public class ThreadingTimerSchedulerTests
{
    [Fact]
    public async Task scheduler_fires_once()
    {
        using var scheduler = new ThreadingTimerScheduler();
        var count = 0;
        var fired = new TaskCompletionSource();
        using var h = scheduler.Schedule(TimeSpan.FromMilliseconds(50), () =>
        {
            Interlocked.Increment(ref count);
            fired.TrySetResult();
            return Task.CompletedTask;
        });
        await fired.Task.WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);
        await Task.Delay(200, TestContext.Current.CancellationToken);
        Assert.Equal(1, count);
    }

    [Fact]
    public async Task scheduler_dispose_cancels()
    {
        using var scheduler = new ThreadingTimerScheduler();
        var count = 0;
        var h = scheduler.Schedule(TimeSpan.FromMilliseconds(100), () => { Interlocked.Increment(ref count); return Task.CompletedTask; });
        h.Dispose();
        await Task.Delay(400, TestContext.Current.CancellationToken);
        Assert.Equal(0, count);
    }

    [Fact]
    public async Task scheduler_callback_exception_is_swallowed()
    {
        using var scheduler = new ThreadingTimerScheduler();
        var second = new TaskCompletionSource();
        using var h1 = scheduler.Schedule(TimeSpan.FromMilliseconds(10), () => throw new InvalidOperationException("x"));
        using var h2 = scheduler.Schedule(TimeSpan.FromMilliseconds(100), () => { second.TrySetResult(); return Task.CompletedTask; });
        await second.Task.WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);
    }
}
