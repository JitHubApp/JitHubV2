using JitHub.Core.Tests.TestSupport;
using JitHub.Core.ViewModels.Gists;
using Xunit;

namespace JitHub.Core.Tests.ViewModels.Gists;

public sealed class GistBackgroundWorkTests
{
    [Fact]
    public void Replace_CancelsThePreviousSourceOfTheSameKind()
    {
        GistBackgroundWork work = new();
        CancellationTokenSource search = work.Replace(GistOperation.Search);
        CancellationTokenSource detail = work.Replace(GistOperation.Detail);

        CancellationTokenSource nextSearch = work.Replace(GistOperation.Search);

        Assert.True(search.IsCancellationRequested);
        Assert.False(detail.IsCancellationRequested);
        Assert.False(nextSearch.IsCancellationRequested);
        work.DisposeSources();
    }

    [Fact]
    public void Replace_LinksTheSourceToTheLifetimeAndTheCallersToken()
    {
        GistBackgroundWork work = new();
        using CancellationTokenSource page = new();
        using CancellationTokenSource caller = new();
        work.StartLifetime(page.Token);
        CancellationTokenSource mutation = work.Replace(GistOperation.Mutation, caller.Token);
        CancellationTokenSource synchronization = work.Replace(GistOperation.Synchronization);

        caller.Cancel();

        Assert.True(mutation.IsCancellationRequested);
        Assert.False(synchronization.IsCancellationRequested);

        page.Cancel();

        Assert.True(synchronization.IsCancellationRequested);
        work.DisposeSources();
    }

    [Fact]
    public async Task WaitForIdleAsync_WaitsForWorkItDoesNotTrack()
    {
        GistBackgroundWork work = new();
        TaskCompletionSource untracked = new();

        Task waiting = work.WaitForIdleAsync([untracked.Task, null], CancellationToken.None);

        Assert.False(waiting.IsCompleted);
        untracked.SetResult();
        await waiting.WaitAsync(AsyncTestWait.HangGuard);
    }

    [Fact]
    public Task WaitForIdleAsync_WaitsForWorkTrackedWhileItWaits() =>
        // Without a synchronization context, finishing the first task resumes the waiter
        // inline, so it has looked for more work before the assertion runs.
        Task.Run(async () =>
        {
            GistBackgroundWork work = new();
            TaskCompletionSource first = new();
            TaskCompletionSource second = new();
            work.Track(first.Task);
            Task waiting = work.WaitForIdleAsync([], CancellationToken.None);

            work.Track(second.Task);
            first.SetResult();

            Assert.False(waiting.IsCompleted);
            second.SetResult();
            await waiting.WaitAsync(AsyncTestWait.HangGuard);
        });

    [Fact]
    public async Task WaitForIdleAsync_IgnoresFailedAndCancelledWork()
    {
        GistBackgroundWork work = new();
        TaskCompletionSource failing = new();
        TaskCompletionSource cancelled = new();
        Task waiting = work.WaitForIdleAsync([failing.Task, cancelled.Task], CancellationToken.None);

        failing.SetException(new InvalidOperationException("Already reported."));
        cancelled.SetCanceled();

        await waiting.WaitAsync(AsyncTestWait.HangGuard);
    }

    [Fact]
    public void CancelAll_CancelsEveryOperationAndTheLifetime()
    {
        GistBackgroundWork work = new();
        CancellationToken lifetime = work.StartLifetime(CancellationToken.None);
        CancellationTokenSource[] sources = Enum.GetValues<GistOperation>()
            .Select(operation => work.Replace(operation))
            .ToArray();

        work.CancelAll();

        Assert.True(lifetime.IsCancellationRequested);
        Assert.All(sources, static source => Assert.True(source.IsCancellationRequested));
        work.DisposeSources();
        Assert.Equal(default, work.LifetimeToken);
    }
}
