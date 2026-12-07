using JitHub.Core.Models.GitHub.Notifications;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.Lifecycle;
using JitHub.Core.Services.Notifications;
using JitHub.Core.Tests.TestSupport;
using JitHub.Core.Tests.TestSupport.Notifications;
using JitHub.Core.ViewModels.Notifications;
using Xunit;

namespace JitHub.Core.Tests.ViewModels.Notifications;

public sealed class NotificationsPageViewModelPollTests
{
    [Fact]
    public async Task Poll_AsksGitHubForTheFirstPageEveryMinute()
    {
        using NotificationsPageHarness harness = new();
        await harness.CreateLoadedAsync("1");

        harness.Time.Advance(NotificationsPageHarness.PollInterval - TimeSpan.FromSeconds(1));
        Assert.Empty(harness.Service.PageRequests);
        harness.Time.Advance(TimeSpan.FromSeconds(1));
        await AsyncTestWait.UntilAsync(() => harness.Service.PageRequests.Count == 1, "the first poll");

        Assert.Equal(
            new NotificationPageRequest("token", "42", NotificationListFilter.Unread, 1, 50, QueryFetchPolicy.NetworkOnly),
            harness.Service.PageRequests[0]);
        Assert.Equal([42L], harness.Auth.TokenRequests);
        NotificationPageRequest second = await harness.StartPollAsync();
        Assert.Equal(QueryFetchPolicy.NetworkOnly, second.FetchPolicy);
    }

    [Fact]
    public async Task Poll_PutsTheFirstPageAheadOfRowsAlreadyLoaded()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1", "2");
        harness.Service.Page = static (_, _) => Task.FromResult(NotificationTestData.Result(
            NotificationTestData.Thread("3"),
            NotificationTestData.Thread("1"),
            NotificationTestData.Thread("4")));

        await harness.StartPollAsync();
        await AsyncTestWait.UntilAsync(() => harness.Inbox.UnreadCount == 3, "the poll's unread count");

        Assert.Equal(["3", "1", "4", "2"], viewModel.Notifications.Select(static item => item.StableKey));
        Assert.Equal("4 notifications", viewModel.ResultCountText);
        Assert.False(viewModel.HasMore);
    }

    [Fact]
    public async Task Poll_WithAFullFirstPage_OffersMoreRows()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1");
        int polls = 0;
        harness.Service.Page = (_, cancellationToken) => Interlocked.Increment(ref polls) == 1
            ? Task.FromResult(NotificationTestData.Result(NotificationTestData.Threads(50)))
            : NotificationTestData.Pending(cancellationToken);

        await harness.StartPollAsync();
        await harness.StartPollAsync();

        Assert.Equal(50, viewModel.Notifications.Count);
        Assert.True(viewModel.HasMore);

        // Current behavior: a poll writes the count text before it records that the list
        // is now partial, so the text keeps the earlier "complete" scope until the next change.
        Assert.Equal("50 notifications", viewModel.ResultCountText);
        viewModel.SearchText = " ";
        Assert.Equal("50 notifications loaded (partial)", viewModel.ResultCountText);
    }

    [Fact]
    public async Task ParticipatingPoll_RefreshesBadgeFromSeparateAccountWideUnreadQuery()
    {
        using NotificationsPageHarness harness = new();
        bool polling = false;
        harness.Service.Page = (request, _) => Task.FromResult(request.Filter == NotificationListFilter.Unread
            ? NotificationTestData.Result(NotificationTestData.Threads(polling ? 4 : 2))
            : NotificationTestData.Result(NotificationTestData.Thread("participating")));
        NotificationsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();
        await viewModel.ChangeFilterAsync(NotificationListFilter.Participating);
        harness.ClearRecords();

        polling = true;
        await harness.StartPollAsync();
        await AsyncTestWait.UntilAsync(() => harness.Inbox.UnreadCount == 4, "the account-wide unread count");

        Assert.Equal("participating", Assert.Single(viewModel.Notifications).StableKey);
        Assert.Equal(
            [
                new NotificationPageRequest("token", "42", NotificationListFilter.Participating, 1, 50, QueryFetchPolicy.NetworkOnly),
                new NotificationPageRequest("token", "42", NotificationListFilter.Unread, 1, 50, QueryFetchPolicy.NetworkOnly)
            ],
            harness.Service.PageRequests);
    }

    [Fact]
    public async Task PollStartedBeforeReadMutation_CannotRestoreOptimisticUnreadState()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1", "2");
        TaskCompletionSource<CachedResult<GitHubNotificationThread[]>> poll =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource mutation = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int polls = 0;
        harness.Service.Page = (_, cancellationToken) => Interlocked.Increment(ref polls) == 1
            ? poll.Task
            : NotificationTestData.Pending(cancellationToken);
        harness.Service.MarkRead = _ => mutation.Task;

        await harness.StartPollAsync();
        NotificationViewItem item = viewModel.Notifications.Single(static entry => entry.StableKey == "1");
        Task markingRead = viewModel.MarkReadCommand.ExecuteAsync(item);

        Assert.False(item.IsUnread);
        Assert.Equal(1, harness.Inbox.UnreadCount);
        poll.SetResult(NotificationTestData.Result(NotificationTestData.Threads(2)));
        await harness.StartPollAsync();

        Assert.False(item.IsUnread);
        Assert.Equal(1, harness.Inbox.UnreadCount);

        mutation.SetResult();
        await markingRead.WaitAsync(AsyncTestWait.HangGuard);

        Assert.False(item.IsUnread);
        Assert.Equal(1, harness.Inbox.UnreadCount);
        Assert.False(harness.Inbox.HasActiveMutations);
        Assert.All(harness.Service.PageRequests, static request => Assert.Equal(QueryFetchPolicy.NetworkOnly, request.FetchPolicy));
    }

    [Fact]
    public async Task MarkAllRead_BlocksStalePollAndClearsRowsAfterSuccess()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1", "2");
        TaskCompletionSource<CachedResult<GitHubNotificationThread[]>> poll =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource mutation = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int polls = 0;
        harness.Service.Page = (_, cancellationToken) => Interlocked.Increment(ref polls) == 1
            ? poll.Task
            : NotificationTestData.Pending(cancellationToken);
        harness.Service.MarkAllRead = _ => mutation.Task;

        await harness.StartPollAsync();
        Task markingAll = viewModel.MarkAllReadCommand.ExecuteAsync(null);
        Assert.Equal(0, harness.Inbox.UnreadCount);
        Assert.All(viewModel.Notifications, static item => Assert.False(item.IsUnread));

        poll.SetResult(NotificationTestData.Result(NotificationTestData.Threads(2)));
        await harness.StartPollAsync();
        Assert.All(viewModel.Notifications, static item => Assert.False(item.IsUnread));

        mutation.SetResult();
        await markingAll.WaitAsync(AsyncTestWait.HangGuard);

        Assert.Empty(viewModel.Notifications);
        Assert.Equal(0, harness.Inbox.UnreadCount);
        Assert.False(harness.Inbox.HasActiveMutations);
    }

    [Fact]
    public async Task Poll_ForAnEarlierFilter_IsDiscarded()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1");
        TaskCompletionSource<CachedResult<GitHubNotificationThread[]>> poll =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        int polls = 0;
        harness.Service.Page = (request, cancellationToken) =>
        {
            if (request.FetchPolicy == QueryFetchPolicy.StaleFirst)
            {
                return Task.FromResult(NotificationTestData.Result(NotificationTestData.Thread("all")));
            }

            return Interlocked.Increment(ref polls) == 1 ? poll.Task : NotificationTestData.Pending(cancellationToken);
        };

        await harness.StartPollAsync();
        await viewModel.ChangeFilterAsync(NotificationListFilter.All);
        poll.SetResult(NotificationTestData.Result(NotificationTestData.Thread("unread-poll")));
        NotificationPageRequest next = await harness.StartPollAsync();

        Assert.Equal(NotificationListFilter.All, next.Filter);
        Assert.Equal("all", Assert.Single(viewModel.Notifications).StableKey);
    }

    [Fact]
    public async Task Poll_ForAFilterSetDirectlyMeanwhile_IsDiscarded()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1");
        TaskCompletionSource<CachedResult<GitHubNotificationThread[]>> poll =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        int polls = 0;
        harness.Service.Page = (_, cancellationToken) =>
            Interlocked.Increment(ref polls) == 1 ? poll.Task : NotificationTestData.Pending(cancellationToken);

        await harness.StartPollAsync();
        viewModel.SelectedFilter = NotificationListFilter.All;
        poll.SetResult(NotificationTestData.Result(NotificationTestData.Thread("unread-poll")));
        NotificationPageRequest next = await harness.StartPollAsync();

        Assert.Equal(NotificationListFilter.All, next.Filter);
        Assert.Equal("1", Assert.Single(viewModel.Notifications).StableKey);
    }

    [Fact]
    public async Task Poll_WithoutAPage_ChangesNothing()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1");
        int polls = 0;
        harness.Service.Page = (_, cancellationToken) => Interlocked.Increment(ref polls) == 1
            ? Task.FromResult(NotificationTestData.Empty())
            : NotificationTestData.Pending(cancellationToken);

        await harness.StartPollAsync();
        await harness.StartPollAsync();

        Assert.Equal("1", Assert.Single(viewModel.Notifications).StableKey);
        Assert.Equal(1, harness.Inbox.UnreadCount);
        Assert.False(viewModel.IsErrorVisible);
    }

    [Fact]
    public async Task PollFailure_KeepsRowsAndSaysBackgroundSyncIsUnavailable()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1", "2");
        harness.Service.Page = static (_, _) =>
            Task.FromException<CachedResult<GitHubNotificationThread[]>>(new HttpRequestException("offline"));

        await harness.StartPollAsync();
        await AsyncTestWait.UntilAsync(() => viewModel.IsErrorVisible, "the poll failure");

        Assert.Equal("Showing 2 notifications already loaded. Background sync is unavailable.", viewModel.ErrorMessage);
        Assert.Equal(2, viewModel.Notifications.Count);
    }

    [Fact]
    public async Task Poll_SignedOut_AsksForNothing()
    {
        using NotificationsPageHarness harness = new();
        await harness.CreateLoadedAsync("1");
        harness.Auth.Token = static _ => null;

        harness.Time.Advance(NotificationsPageHarness.PollInterval);
        await AsyncTestWait.UntilAsync(() => harness.Auth.TokenRequests.Count == 1, "the first poll");
        harness.Time.Advance(NotificationsPageHarness.PollInterval);
        await AsyncTestWait.UntilAsync(() => harness.Auth.TokenRequests.Count == 2, "the second poll");

        Assert.Empty(harness.Service.PageRequests);
    }

    [Fact]
    public async Task Polling_IsTrackedAndDrainsDuringApplicationShutdown()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1");

        Assert.Equal(1, harness.Tasks.ActiveTaskCount);
        viewModel.Dispose();
        ApplicationTaskShutdownResult shutdown = await harness.Tasks.ShutdownAsync(TimeSpan.FromSeconds(2));

        Assert.True(shutdown.Completed);
        Assert.Equal(0, shutdown.PendingTaskCount);
        Assert.Equal(0, harness.Tasks.ActiveTaskCount);
    }

    [Fact]
    public async Task Polling_StopsWhenTheAccountIsCancelled()
    {
        using NotificationsPageHarness harness = new();
        await harness.CreateLoadedAsync("1");

        await harness.Tasks.CancelAccountAsync("42").WaitAsync(AsyncTestWait.HangGuard);

        Assert.Equal(0, harness.Tasks.ActiveTaskCount);
        harness.Time.Advance(NotificationsPageHarness.PollInterval * 3);
        Assert.Empty(harness.Service.PageRequests);
    }

    [Fact]
    public async Task Dispose_StopsPolling()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1");

        viewModel.Dispose();
        await AsyncTestWait.UntilAsync(() => harness.Tasks.ActiveTaskCount == 0, "the poll to stop");
        harness.Time.Advance(NotificationsPageHarness.PollInterval * 3);

        Assert.Empty(harness.Service.PageRequests);
    }
}
