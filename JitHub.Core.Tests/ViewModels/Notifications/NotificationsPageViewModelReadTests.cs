using JitHub.Core.Models.GitHub.Notifications;
using JitHub.Core.Services.Notifications;
using JitHub.Core.Tests.TestSupport;
using JitHub.Core.Tests.TestSupport.Notifications;
using JitHub.Core.ViewModels.Notifications;
using Xunit;

namespace JitHub.Core.Tests.ViewModels.Notifications;

public sealed class NotificationsPageViewModelReadTests
{
    [Fact]
    public async Task MarkRead_InTheUnreadList_RemovesTheRow()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1", "2");
        NotificationViewItem item = viewModel.Notifications[0];

        await viewModel.MarkReadCommand.ExecuteAsync(item);

        Assert.Equal(["mark-read 42 1"], harness.Service.ThreadRequests);
        Assert.False(item.IsUnread);
        Assert.False(item.IsBusy);
        Assert.Equal("2", Assert.Single(viewModel.Notifications).StableKey);
        Assert.Equal("1 notification", viewModel.ResultCountText);
        Assert.Equal(1, harness.Inbox.UnreadCount);
        Assert.False(harness.Inbox.HasActiveMutations);
        Assert.Equal(["action=mark_read result=success"], harness.Events("notifications.action.executed"));
    }

    [Fact]
    public async Task MarkRead_InTheAllList_KeepsTheRowAsRead()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1", "2");
        await viewModel.ChangeFilterAsync(NotificationListFilter.All);
        NotificationViewItem item = viewModel.Notifications[0];

        await viewModel.MarkReadCommand.ExecuteAsync(item);

        Assert.Equal(2, viewModel.Notifications.Count);
        Assert.False(viewModel.Notifications[0].IsUnread);
        Assert.Equal(1, harness.Inbox.UnreadCount);
    }

    [Fact]
    public async Task FailedReadMutation_RestoresRowAndAccountWideCount()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1", "2");
        harness.Service.MarkRead = static _ => Task.FromException(new InvalidOperationException("offline"));
        NotificationViewItem item = viewModel.Notifications[0];

        await viewModel.MarkReadCommand.ExecuteAsync(item);

        Assert.True(item.IsUnread);
        Assert.False(item.IsBusy);
        Assert.Equal(2, viewModel.Notifications.Count);
        Assert.Equal(2, harness.Inbox.UnreadCount);
        Assert.True(viewModel.IsErrorVisible);
        Assert.Equal("The notification read state could not be updated.", viewModel.ErrorMessage);
        Assert.False(harness.Inbox.HasActiveMutations);
        Assert.Equal(["action=mark_read result=error"], harness.Events("notifications.action.executed"));
    }

    [Fact]
    public async Task CancelledReadMutation_RestoresTheRowQuietly()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1", "2");
        harness.Service.MarkRead = static _ => Task.FromCanceled(new CancellationToken(canceled: true));
        NotificationViewItem item = viewModel.Notifications[0];

        await viewModel.MarkReadCommand.ExecuteAsync(item);

        Assert.True(item.IsUnread);
        Assert.Equal(2, harness.Inbox.UnreadCount);
        Assert.False(viewModel.IsErrorVisible);
        Assert.Equal(["action=mark_read result=cancelled"], harness.Events("notifications.action.executed"));
    }

    [Fact]
    public async Task ReadNotification_DoesNotExposeOrInvokeUnsupportedUnreadMutation()
    {
        using NotificationsPageHarness harness = new();
        harness.Service.Page = static (_, _) => Task.FromResult(NotificationTestData.Result(NotificationTestData.Thread("1", unread: false)));
        NotificationsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();
        await viewModel.ChangeFilterAsync(NotificationListFilter.All);
        NotificationViewItem item = viewModel.Notifications.Single();

        await viewModel.MarkReadCommand.ExecuteAsync(item);

        Assert.False(item.IsUnread);
        Assert.Equal("Mark as read", item.ReadActionLabel);
        Assert.Empty(harness.Service.ThreadRequests);
    }

    [Fact]
    public async Task MarkRead_WithoutARow_DoesNothing()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1");

        await viewModel.MarkReadCommand.ExecuteAsync(null);

        Assert.Empty(harness.Service.ThreadRequests);
        Assert.Empty(harness.Auth.TokenRequests);
    }

    [Fact]
    public async Task MarkRead_OnABusyRow_DoesNothing()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1");
        TaskCompletionSource<GitHubNotificationSubscription> mute = new(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Service.Mute = _ => mute.Task;
        NotificationViewItem item = viewModel.Notifications[0];
        Task muting = viewModel.ToggleMuteCommand.ExecuteAsync(item);

        await viewModel.MarkReadCommand.ExecuteAsync(item);

        Assert.DoesNotContain(harness.Service.ThreadRequests, static request => request.StartsWith("mark-read", StringComparison.Ordinal));
        Assert.True(item.IsUnread);
        mute.SetResult(NotificationTestData.Subscription(subscribed: false, ignored: true));
        await muting.WaitAsync(AsyncTestWait.HangGuard);
    }

    [Fact]
    public async Task MarkRead_WhileMarkingAllRead_DoesNothing()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1");
        TaskCompletionSource markAll = new(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Service.MarkAllRead = _ => markAll.Task;
        Task markingAll = viewModel.MarkAllReadCommand.ExecuteAsync(null);

        await viewModel.MarkReadCommand.ExecuteAsync(viewModel.Notifications[0]);

        Assert.Equal(["mark-all-read 42"], harness.Service.ThreadRequests);
        markAll.SetResult();
        await markingAll.WaitAsync(AsyncTestWait.HangGuard);
    }

    [Fact]
    public async Task MarkAllRead_IsAvailableOnlyWithUnreadNotifications()
    {
        using NotificationsPageHarness harness = new();
        harness.Service.Page = static (_, _) => Task.FromResult(NotificationTestData.Result(NotificationTestData.Thread("1", unread: false)));
        NotificationsPageViewModel readOnly = harness.Create();
        await readOnly.InitializeAsync();

        Assert.False(readOnly.MarkAllReadCommand.CanExecute(null));

        using NotificationsPageHarness unreadHarness = new();
        NotificationsPageViewModel unread = await unreadHarness.CreateLoadedAsync("1");

        Assert.True(unread.MarkAllReadCommand.CanExecute(null));
    }

    [Fact]
    public async Task MarkAllRead_IsUnavailableWhileARowIsChanging()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1");
        TaskCompletionSource markRead = new(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Service.MarkRead = _ => markRead.Task;
        int availabilityChanges = 0;
        viewModel.MarkAllReadCommand.CanExecuteChanged += (_, _) => availabilityChanges++;

        Task marking = viewModel.MarkReadCommand.ExecuteAsync(viewModel.Notifications[0]);

        Assert.False(viewModel.MarkAllReadCommand.CanExecute(null));
        Assert.True(availabilityChanges > 0);
        markRead.SetException(new InvalidOperationException("offline"));
        await marking.WaitAsync(AsyncTestWait.HangGuard);
        Assert.True(viewModel.MarkAllReadCommand.CanExecute(null));
    }

    [Fact]
    public async Task MarkAllRead_MarksEveryRowReadAndBusyUntilGitHubAnswers()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1", "2");
        TaskCompletionSource markAll = new(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Service.MarkAllRead = _ => markAll.Task;
        NotificationViewItem[] rows = viewModel.Notifications.ToArray();

        Task markingAll = viewModel.MarkAllReadCommand.ExecuteAsync(null);

        Assert.True(viewModel.IsMarkAllReadInProgress);
        Assert.False(viewModel.MarkAllReadCommand.CanExecute(null));
        Assert.All(rows, static item => Assert.True(item.IsBusy));
        Assert.All(rows, static item => Assert.False(item.IsUnread));
        Assert.Equal(0, harness.Inbox.UnreadCount);
        markAll.SetResult();
        await markingAll.WaitAsync(AsyncTestWait.HangGuard);

        Assert.Equal(["mark-all-read 42"], harness.Service.ThreadRequests);
        Assert.False(viewModel.IsMarkAllReadInProgress);
        Assert.Empty(viewModel.Notifications);
        Assert.True(viewModel.IsEmpty);
        Assert.Equal(["action=mark_all_read result=success"], harness.Events("notifications.action.executed"));
    }

    [Fact]
    public async Task MarkAllRead_InTheAllList_KeepsRowsAsRead()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1", "2");
        await viewModel.ChangeFilterAsync(NotificationListFilter.All);

        await viewModel.MarkAllReadCommand.ExecuteAsync(null);

        Assert.Equal(2, viewModel.Notifications.Count);
        Assert.All(viewModel.Notifications, static item => Assert.False(item.IsUnread));
        Assert.All(viewModel.Notifications, static item => Assert.False(item.IsBusy));
        Assert.False(viewModel.MarkAllReadCommand.CanExecute(null));
    }

    [Fact]
    public async Task FailedMarkAllRead_RestoresEveryRowAndShowsAnError()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1", "2");
        harness.Service.MarkAllRead = static _ => Task.FromException(new InvalidOperationException("offline"));

        await viewModel.MarkAllReadCommand.ExecuteAsync(null);

        Assert.Equal(2, viewModel.Notifications.Count);
        Assert.All(viewModel.Notifications, static item => Assert.True(item.IsUnread));
        Assert.All(viewModel.Notifications, static item => Assert.False(item.IsBusy));
        Assert.Equal(2, harness.Inbox.UnreadCount);
        Assert.Equal("Notifications could not be marked as read.", viewModel.ErrorMessage);
        Assert.False(viewModel.IsMarkAllReadInProgress);
        Assert.True(viewModel.MarkAllReadCommand.CanExecute(null));
        Assert.Equal(["action=mark_all_read result=error"], harness.Events("notifications.action.executed"));
    }

    [Fact]
    public async Task CancelledMarkAllRead_RestoresEveryRowQuietly()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1", "2");
        harness.Service.MarkAllRead = static _ => Task.FromCanceled(new CancellationToken(canceled: true));

        await viewModel.MarkAllReadCommand.ExecuteAsync(null);

        Assert.All(viewModel.Notifications, static item => Assert.True(item.IsUnread));
        Assert.Equal(2, harness.Inbox.UnreadCount);
        Assert.False(viewModel.IsErrorVisible);
        Assert.Equal(["action=mark_all_read result=cancelled"], harness.Events("notifications.action.executed"));
    }

    [Fact]
    public async Task OpenNotification_OpensTheThreadThenMarksItReadAfterAQuarterSecond()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1", "2");
        NotificationViewItem item = viewModel.Notifications[0];

        viewModel.OpenNotificationCommand.Execute(item);

        Assert.Equal(["1 notifications"], harness.Opened);
        Assert.Equal(2, harness.Tasks.ActiveTaskCount);
        harness.Time.Advance(NotificationsPageHarness.MarkReadAfterOpenDelay - TimeSpan.FromMilliseconds(1));
        Assert.Empty(harness.Service.ThreadRequests);
        Assert.True(item.IsUnread);
        harness.Time.Advance(TimeSpan.FromMilliseconds(1));
        await AsyncTestWait.UntilAsync(() => harness.Events("notifications.action.executed").Count == 1, "the automatic mark read");

        Assert.Equal(["mark-read 42 1"], harness.Service.ThreadRequests);
        Assert.Equal(["action=mark_read result=success"], harness.Events("notifications.action.executed"));
        Assert.False(item.IsUnread);
    }

    [Fact]
    public async Task OpenNotification_OfAReadThread_OnlyOpensIt()
    {
        using NotificationsPageHarness harness = new();
        harness.Service.Page = static (_, _) => Task.FromResult(NotificationTestData.Result(NotificationTestData.Thread("1", unread: false)));
        NotificationsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();

        viewModel.OpenNotificationCommand.Execute(viewModel.Notifications[0]);

        Assert.Equal(["1 notifications"], harness.Opened);
        Assert.Equal(1, harness.Tasks.ActiveTaskCount);
    }

    [Fact]
    public async Task OpenNotification_WithoutARow_DoesNothing()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1");

        viewModel.OpenNotificationCommand.Execute(null);

        Assert.Empty(harness.Opened);
        Assert.Equal(1, harness.Tasks.ActiveTaskCount);
    }

    [Fact]
    public async Task AutomaticMarkRead_UsesCoordinatorAccountCancellation()
    {
        using NotificationsPageHarness harness = new();
        TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        bool cancellationObserved = false;
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1");
        harness.Service.MarkRead = async cancellationToken =>
        {
            started.TrySetResult();
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                cancellationObserved = true;
                throw;
            }
        };

        viewModel.OpenNotificationCommand.Execute(viewModel.Notifications[0]);
        harness.Time.Advance(NotificationsPageHarness.MarkReadAfterOpenDelay);
        await started.Task.WaitAsync(AsyncTestWait.HangGuard);
        await harness.Tasks.CancelAccountAsync("42").WaitAsync(AsyncTestWait.HangGuard);

        Assert.True(cancellationObserved);
        Assert.Single(harness.Service.ThreadRequests);
        Assert.Equal(0, harness.Tasks.ActiveTaskCount);
        Assert.Equal(["action=mark_read result=cancelled"], harness.Events("notifications.action.executed"));
    }

    [Fact]
    public async Task RowCommands_RunThePageActionsForTheirRow()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1", "2", "3", "4");
        NotificationViewItem[] rows = viewModel.Notifications.ToArray();

        rows[0].OpenCommand!.Execute(null);
        rows[1].MarkReadCommand!.Execute(null);
        await AsyncTestWait.UntilAsync(() => harness.Events("notifications.action.executed").Count == 1, "the row's mark read");
        rows[2].ToggleSubscriptionCommand!.Execute(null);
        await AsyncTestWait.UntilAsync(() => harness.Events("notifications.action.executed").Count == 2, "the row's follow change");
        rows[3].ToggleMuteCommand!.Execute(null);
        await AsyncTestWait.UntilAsync(() => harness.Events("notifications.action.executed").Count == 3, "the row's mute change");

        Assert.Equal(["1 notifications"], harness.Opened);
        Assert.Equal(
            ["mark-read 42 2", "subscription 42 3", "unsubscribe 42 3", "subscription 42 4", "mute 42 4"],
            harness.Service.ThreadRequests);
    }
}
