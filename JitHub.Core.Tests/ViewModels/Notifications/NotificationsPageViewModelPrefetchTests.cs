using JitHub.Core.Models.GitHub.Notifications;
using JitHub.Core.Tests.TestSupport;
using JitHub.Core.Tests.TestSupport.Notifications;
using JitHub.Core.ViewModels.Notifications;
using Xunit;

namespace JitHub.Core.Tests.ViewModels.Notifications;

public sealed class NotificationsPageViewModelPrefetchTests
{
    private static readonly TimeSpan OneTick = TimeSpan.FromMilliseconds(1);

    [Fact]
    public async Task PrefetchDestination_StartsOnceThePointerHasRestedOnTheRow()
    {
        using NotificationsPageHarness harness = new();
        PrefetchRecorder prefetch = new();
        harness.Prefetch = prefetch.RunAsync;
        NotificationsPageViewModel viewModel = harness.Create();
        NotificationViewItem item = NotificationViewItem.Create(NotificationTestData.Thread("1"));

        Task prediction = viewModel.PrefetchDestinationAsync(item);
        harness.Time.Advance(NotificationsPageHarness.PrefetchDwell - OneTick);

        Assert.Empty(prefetch.Threads);
        Assert.False(prediction.IsCompleted);
        harness.Time.Advance(OneTick);
        await prediction.WaitAsync(AsyncTestWait.HangGuard);
        Assert.Same(item.Thread, Assert.Single(prefetch.Threads));
        Assert.False(prefetch.Tokens.Single().CanBeCanceled);
    }

    [Fact]
    public async Task PrefetchDestination_FailureDoesNotAlterInboxState()
    {
        using NotificationsPageHarness harness = new();
        harness.Prefetch = static (_, _) => Task.FromException(new InvalidOperationException("prefetch failed"));
        NotificationsPageViewModel viewModel = harness.Create();
        NotificationViewItem item = NotificationViewItem.Create(NotificationTestData.Thread("failure"));

        Task prediction = viewModel.PrefetchDestinationAsync(item);
        harness.Time.Advance(NotificationsPageHarness.PrefetchDwell);
        await prediction.WaitAsync(AsyncTestWait.HangGuard);

        Assert.Equal(string.Empty, viewModel.ErrorMessage);
        Assert.False(viewModel.IsErrorVisible);
        Assert.False(item.IsBusy);
    }

    [Fact]
    public async Task PrefetchDestination_CancelledBeforeDwellDoesNotStartWork()
    {
        using NotificationsPageHarness harness = new();
        PrefetchRecorder prefetch = new();
        harness.Prefetch = prefetch.RunAsync;
        NotificationsPageViewModel viewModel = harness.Create();
        NotificationViewItem item = NotificationViewItem.Create(NotificationTestData.Thread("cancel"));

        Task prediction = viewModel.PrefetchDestinationAsync(item);
        viewModel.CancelDestinationPrefetch();
        await prediction.WaitAsync(AsyncTestWait.HangGuard);
        harness.Time.Advance(NotificationsPageHarness.PrefetchDwell);

        Assert.Empty(prefetch.Threads);
    }

    [Fact]
    public async Task PrefetchDestination_ForTheSameRowAgain_ReusesTheWaitingPrediction()
    {
        using NotificationsPageHarness harness = new();
        PrefetchRecorder prefetch = new();
        harness.Prefetch = prefetch.RunAsync;
        NotificationsPageViewModel viewModel = harness.Create();
        NotificationViewItem item = NotificationViewItem.Create(NotificationTestData.Thread("1"));

        Task first = viewModel.PrefetchDestinationAsync(item);
        Task second = viewModel.PrefetchDestinationAsync(item);
        harness.Time.Advance(NotificationsPageHarness.PrefetchDwell);
        await second.WaitAsync(AsyncTestWait.HangGuard);

        Assert.Same(first, second);
        Assert.Single(prefetch.Threads);
    }

    [Fact]
    public async Task PrefetchDestination_ForARowAlreadyPrefetched_DoesNotFetchAgain()
    {
        using NotificationsPageHarness harness = new();
        PrefetchRecorder prefetch = new();
        harness.Prefetch = prefetch.RunAsync;
        NotificationsPageViewModel viewModel = harness.Create();
        NotificationViewItem item = NotificationViewItem.Create(NotificationTestData.Thread("1"));
        Task first = viewModel.PrefetchDestinationAsync(item);
        harness.Time.Advance(NotificationsPageHarness.PrefetchDwell);
        await first.WaitAsync(AsyncTestWait.HangGuard);

        Task again = viewModel.PrefetchDestinationAsync(item);
        harness.Time.Advance(NotificationsPageHarness.PrefetchDwell);

        Assert.Same(first, again);
        Assert.Single(prefetch.Threads);
    }

    [Fact]
    public async Task PrefetchDestination_ForAnotherRow_CancelsTheWaitingPrediction()
    {
        using NotificationsPageHarness harness = new();
        PrefetchRecorder prefetch = new();
        harness.Prefetch = prefetch.RunAsync;
        NotificationsPageViewModel viewModel = harness.Create();
        NotificationViewItem first = NotificationViewItem.Create(NotificationTestData.Thread("1"));
        NotificationViewItem second = NotificationViewItem.Create(NotificationTestData.Thread("2"));

        Task firstPrediction = viewModel.PrefetchDestinationAsync(first);
        Task secondPrediction = viewModel.PrefetchDestinationAsync(second);
        await firstPrediction.WaitAsync(AsyncTestWait.HangGuard);
        harness.Time.Advance(NotificationsPageHarness.PrefetchDwell);
        await secondPrediction.WaitAsync(AsyncTestWait.HangGuard);

        Assert.Equal(["2"], prefetch.Threads.Select(static thread => thread.Id));
    }

    [Fact]
    public void PrefetchDestination_WithoutARowOrAPrefetch_DoesNothing()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel withoutPrefetch = harness.Create();
        PrefetchRecorder prefetch = new();
        harness.Prefetch = prefetch.RunAsync;
        NotificationsPageViewModel withPrefetch = harness.Create();
        NotificationViewItem item = NotificationViewItem.Create(NotificationTestData.Thread("1"));

        Assert.True(withoutPrefetch.PrefetchDestinationAsync(item).IsCompletedSuccessfully);
        Assert.True(withoutPrefetch.PromoteDestinationPrefetchAsync(item).IsCompletedSuccessfully);
        Assert.True(withPrefetch.PrefetchDestinationAsync(null).IsCompletedSuccessfully);
        Assert.True(withPrefetch.PromoteDestinationPrefetchAsync(null).IsCompletedSuccessfully);
        Assert.Empty(prefetch.Threads);
    }

    [Fact]
    public async Task PromoteDestinationPrefetch_StartsImmediatelyAndSurvivesPageDisposal()
    {
        using NotificationsPageHarness harness = new();
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        PrefetchRecorder prefetch = new(release.Task);
        harness.Prefetch = prefetch.RunAsync;
        NotificationsPageViewModel viewModel = harness.Create();
        NotificationViewItem item = NotificationViewItem.Create(NotificationTestData.Thread("promote"));

        Task hover = viewModel.PrefetchDestinationAsync(item);
        Task promoted = viewModel.PromoteDestinationPrefetchAsync(item);
        viewModel.Dispose();
        release.SetResult();
        await Task.WhenAll(hover, promoted).WaitAsync(AsyncTestWait.HangGuard);

        Assert.Single(prefetch.Threads);
        Assert.False(prefetch.Tokens.Single().CanBeCanceled);
    }

    [Fact]
    public async Task PromoteDestinationPrefetch_JoinsPredictionThatAlreadyPassedIntentThreshold()
    {
        using NotificationsPageHarness harness = new();
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        PrefetchRecorder prefetch = new(release.Task);
        harness.Prefetch = prefetch.RunAsync;
        NotificationsPageViewModel viewModel = harness.Create();
        NotificationViewItem item = NotificationViewItem.Create(NotificationTestData.Thread("join-started"));

        Task hover = viewModel.PrefetchDestinationAsync(item);
        harness.Time.Advance(NotificationsPageHarness.PrefetchDwell);
        await prefetch.Started.WaitAsync(AsyncTestWait.HangGuard);
        Task promoted = viewModel.PromoteDestinationPrefetchAsync(item);
        release.SetResult();
        await Task.WhenAll(hover, promoted).WaitAsync(AsyncTestWait.HangGuard);

        Assert.Single(prefetch.Threads);
        Assert.False(prefetch.Tokens.Single().CanBeCanceled);
    }

    [Fact]
    public async Task PromoteDestinationPrefetch_ForAnotherRow_CancelsTheWaitingPrediction()
    {
        using NotificationsPageHarness harness = new();
        PrefetchRecorder prefetch = new();
        harness.Prefetch = prefetch.RunAsync;
        NotificationsPageViewModel viewModel = harness.Create();
        NotificationViewItem hovered = NotificationViewItem.Create(NotificationTestData.Thread("hovered"));
        NotificationViewItem clicked = NotificationViewItem.Create(NotificationTestData.Thread("clicked"));

        Task hover = viewModel.PrefetchDestinationAsync(hovered);
        await viewModel.PromoteDestinationPrefetchAsync(clicked).WaitAsync(AsyncTestWait.HangGuard);
        await hover.WaitAsync(AsyncTestWait.HangGuard);
        harness.Time.Advance(NotificationsPageHarness.PrefetchDwell);

        Assert.Equal(["clicked"], prefetch.Threads.Select(static thread => thread.Id));
    }

    [Fact]
    public async Task PromoteDestinationPrefetch_IgnoresFailures()
    {
        using NotificationsPageHarness harness = new();
        harness.Prefetch = static (_, _) => Task.FromException(new InvalidOperationException("prefetch failed"));
        NotificationsPageViewModel viewModel = harness.Create();
        NotificationViewItem item = NotificationViewItem.Create(NotificationTestData.Thread("1"));

        await viewModel.PromoteDestinationPrefetchAsync(item).WaitAsync(AsyncTestWait.HangGuard);

        Assert.False(viewModel.IsErrorVisible);
    }

    [Fact]
    public async Task PrefetchDestination_AfterPromotion_ReusesThePromotedRequest()
    {
        using NotificationsPageHarness harness = new();
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        PrefetchRecorder prefetch = new(release.Task);
        harness.Prefetch = prefetch.RunAsync;
        NotificationsPageViewModel viewModel = harness.Create();
        NotificationViewItem item = NotificationViewItem.Create(NotificationTestData.Thread("1"));
        Task promoted = viewModel.PromoteDestinationPrefetchAsync(item);

        Task hover = viewModel.PrefetchDestinationAsync(item);
        harness.Time.Advance(NotificationsPageHarness.PrefetchDwell);

        Assert.False(hover.IsCompleted);
        release.SetResult();
        await Task.WhenAll(hover, promoted).WaitAsync(AsyncTestWait.HangGuard);
        Assert.Single(prefetch.Threads);
    }

    [Fact]
    public async Task CancelDestinationPrefetch_AfterTheFetchStarted_LetsItFinishAndForgetsTheRow()
    {
        using NotificationsPageHarness harness = new();
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        PrefetchRecorder prefetch = new(release.Task);
        harness.Prefetch = prefetch.RunAsync;
        NotificationsPageViewModel viewModel = harness.Create();
        NotificationViewItem item = NotificationViewItem.Create(NotificationTestData.Thread("1"));
        Task first = viewModel.PrefetchDestinationAsync(item);
        harness.Time.Advance(NotificationsPageHarness.PrefetchDwell);
        await prefetch.Started.WaitAsync(AsyncTestWait.HangGuard);

        viewModel.CancelDestinationPrefetch();
        release.SetResult();
        await first.WaitAsync(AsyncTestWait.HangGuard);
        Task second = viewModel.PrefetchDestinationAsync(item);
        harness.Time.Advance(NotificationsPageHarness.PrefetchDwell);
        await second.WaitAsync(AsyncTestWait.HangGuard);

        Assert.NotSame(first, second);
        Assert.Equal(2, prefetch.Threads.Count);
    }

    /// <summary>Records each prefetch, and holds it open until <c>release</c> completes.</summary>
    private sealed class PrefetchRecorder(Task? release = null)
    {
        private readonly object _gate = new();
        private readonly List<GitHubNotificationThread> _threads = [];
        private readonly List<CancellationToken> _tokens = [];
        private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Started => _started.Task;

        public IReadOnlyList<GitHubNotificationThread> Threads
        {
            get
            {
                lock (_gate)
                {
                    return _threads.ToArray();
                }
            }
        }

        public IReadOnlyList<CancellationToken> Tokens
        {
            get
            {
                lock (_gate)
                {
                    return _tokens.ToArray();
                }
            }
        }

        public Task RunAsync(GitHubNotificationThread thread, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                _threads.Add(thread);
                _tokens.Add(cancellationToken);
            }

            _started.TrySetResult();
            return release ?? Task.CompletedTask;
        }
    }
}
