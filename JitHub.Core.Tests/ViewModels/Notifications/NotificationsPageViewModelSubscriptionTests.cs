using JitHub.Core.Models.GitHub.Notifications;
using JitHub.Core.Tests.TestSupport;
using JitHub.Core.Tests.TestSupport.Notifications;
using JitHub.Core.ViewModels.Notifications;
using Xunit;

namespace JitHub.Core.Tests.ViewModels.Notifications;

public sealed class NotificationsPageViewModelSubscriptionTests
{
    [Fact]
    public async Task FollowUnsubscribeMuteAndUnmute_ExposeTruthfulReturnedState()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1");
        harness.Service.Subscription = static _ => Task.FromResult<GitHubNotificationSubscription?>(
            NotificationTestData.Subscription(subscribed: false, ignored: false));
        NotificationViewItem item = viewModel.Notifications[0];
        await viewModel.EnsureSubscriptionStateAsync(item);

        Assert.Equal("Follow thread", item.SubscriptionActionLabel);
        await viewModel.ToggleSubscriptionCommand.ExecuteAsync(item);
        Assert.True(item.IsSubscribed);
        Assert.False(item.IsMuted);
        Assert.Equal("Unsubscribe from thread", item.SubscriptionActionLabel);

        await viewModel.ToggleSubscriptionCommand.ExecuteAsync(item);
        Assert.False(item.IsSubscribed);
        Assert.False(item.IsMuted);

        await viewModel.ToggleMuteCommand.ExecuteAsync(item);
        Assert.True(item.IsMuted);
        Assert.False(item.IsSubscribed);
        Assert.Equal("Unmute thread", item.MuteActionLabel);

        await viewModel.ToggleMuteCommand.ExecuteAsync(item);
        Assert.False(item.IsMuted);
        Assert.True(item.IsSubscribed);

        Assert.Equal(
            ["subscription 42 1", "subscribe 42 1", "unsubscribe 42 1", "mute 42 1", "unmute 42 1"],
            harness.Service.ThreadRequests);
        Assert.Equal(
            [
                "action=follow result=success",
                "action=unsubscribe result=success",
                "action=mute result=success",
                "action=unmute result=success"
            ],
            harness.Events("notifications.action.executed"));
        Assert.False(harness.Inbox.HasActiveMutations);
    }

    [Fact]
    public async Task Toggle_FetchesTheThreadSubscriptionFirst()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1");
        NotificationViewItem item = viewModel.Notifications[0];

        await viewModel.ToggleSubscriptionCommand.ExecuteAsync(item);

        Assert.Equal(["subscription 42 1", "unsubscribe 42 1"], harness.Service.ThreadRequests);
        Assert.True(item.IsSubscriptionStateKnown);
        Assert.False(item.IsSubscribed);
        Assert.False(item.IsBusy);
    }

    [Fact]
    public async Task Toggle_WhenTheSubscriptionStaysUnknown_ChangesNothing()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1");
        harness.Service.Subscription = static _ => Task.FromResult<GitHubNotificationSubscription?>(null);
        NotificationViewItem item = viewModel.Notifications[0];

        await viewModel.ToggleMuteCommand.ExecuteAsync(item);

        Assert.Equal(["subscription 42 1"], harness.Service.ThreadRequests);
        Assert.False(item.IsSubscriptionStateKnown);
        Assert.Empty(harness.Events("notifications.action.executed"));
    }

    [Fact]
    public async Task Toggle_WithoutARowOrOnABusyRow_DoesNothing()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1");
        NotificationViewItem item = viewModel.Notifications[0];
        item.IsBusy = true;

        await viewModel.ToggleSubscriptionCommand.ExecuteAsync(null);
        await viewModel.ToggleMuteCommand.ExecuteAsync(null);
        await viewModel.ToggleSubscriptionCommand.ExecuteAsync(item);
        await viewModel.ToggleMuteCommand.ExecuteAsync(item);

        Assert.Empty(harness.Service.ThreadRequests);
        Assert.Empty(harness.Auth.TokenRequests);
    }

    [Fact]
    public async Task Toggle_WithoutAToken_DoesNothing()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1");
        harness.Auth.Token = static _ => null;

        await viewModel.ToggleMuteCommand.ExecuteAsync(viewModel.Notifications[0]);

        Assert.Empty(harness.Service.ThreadRequests);
        Assert.False(viewModel.IsErrorVisible);
    }

    [Fact]
    public async Task EnsureSubscriptionState_AsksOnlyOnce()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1");
        NotificationViewItem item = viewModel.Notifications[0];

        await viewModel.EnsureSubscriptionStateAsync(item);
        await viewModel.EnsureSubscriptionStateAsync(item);

        Assert.Equal(["subscription 42 1"], harness.Service.ThreadRequests);
        Assert.Equal([42L, 42L], harness.Auth.TokenRequests);
        Assert.True(item.IsSubscribed);
        Assert.False(item.IsBusy);
    }

    [Fact]
    public async Task EnsureSubscriptionState_ShowsTheRowAsBusyWhileItAsks()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1");
        TaskCompletionSource<GitHubNotificationSubscription?> subscription =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Service.Subscription = _ => subscription.Task;
        NotificationViewItem item = viewModel.Notifications[0];

        Task ensuring = viewModel.EnsureSubscriptionStateAsync(item);

        Assert.True(item.IsBusy);
        subscription.SetResult(NotificationTestData.Subscription(subscribed: false, ignored: true));
        await ensuring.WaitAsync(AsyncTestWait.HangGuard);
        Assert.False(item.IsBusy);
        Assert.True(item.IsMuted);
    }

    [Fact]
    public async Task EnsureSubscriptionState_WithoutARow_StillRefreshesTheSession()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1");

        await viewModel.EnsureSubscriptionStateAsync(null);

        Assert.Empty(harness.Service.ThreadRequests);
        Assert.Equal([42L], harness.Auth.TokenRequests);
    }

    [Fact]
    public async Task EnsureSubscriptionState_Failure_SaysSettingsAreUnavailable()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1");
        harness.Service.Subscription = static _ =>
            Task.FromException<GitHubNotificationSubscription?>(new InvalidOperationException("offline"));
        NotificationViewItem item = viewModel.Notifications[0];

        await viewModel.EnsureSubscriptionStateAsync(item);

        Assert.True(viewModel.IsErrorVisible);
        Assert.Equal("Thread notification settings are temporarily unavailable.", viewModel.ErrorMessage);
        Assert.False(item.IsSubscriptionStateKnown);
        Assert.False(item.IsBusy);
    }

    [Fact]
    public async Task EnsureSubscriptionState_Cancelled_StaysQuiet()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1");
        harness.Service.Subscription = static _ =>
            Task.FromCanceled<GitHubNotificationSubscription?>(new CancellationToken(canceled: true));
        NotificationViewItem item = viewModel.Notifications[0];

        await viewModel.EnsureSubscriptionStateAsync(item);

        Assert.False(viewModel.IsErrorVisible);
        Assert.False(item.IsSubscriptionStateKnown);
        Assert.False(item.IsBusy);
    }

    [Fact]
    public async Task Follow_ShowsTheNewStateWhileGitHubAnswers()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1");
        harness.Service.Subscription = static _ => Task.FromResult<GitHubNotificationSubscription?>(
            NotificationTestData.Subscription(subscribed: false, ignored: true));
        TaskCompletionSource<GitHubNotificationSubscription> follow = new(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Service.Subscribe = _ => follow.Task;
        NotificationViewItem item = viewModel.Notifications[0];
        await viewModel.EnsureSubscriptionStateAsync(item);

        Task following = viewModel.ToggleSubscriptionCommand.ExecuteAsync(item);

        Assert.True(item.IsSubscribed);
        Assert.False(item.IsMuted);
        Assert.True(item.IsBusy);
        Assert.False(item.IsActionEnabled);
        Assert.True(harness.Inbox.HasActiveMutations);
        Assert.False(viewModel.MarkAllReadCommand.CanExecute(null));
        follow.SetResult(NotificationTestData.Subscription(subscribed: true, ignored: false));
        await following.WaitAsync(AsyncTestWait.HangGuard);

        Assert.False(item.IsBusy);
        Assert.False(harness.Inbox.HasActiveMutations);
        Assert.True(viewModel.MarkAllReadCommand.CanExecute(null));
    }

    [Fact]
    public async Task Unmute_ShowsFollowingWhileGitHubAnswers()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1");
        harness.Service.Subscription = static _ => Task.FromResult<GitHubNotificationSubscription?>(
            NotificationTestData.Subscription(subscribed: false, ignored: true));
        TaskCompletionSource<GitHubNotificationSubscription> unmute = new(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Service.Unmute = _ => unmute.Task;
        NotificationViewItem item = viewModel.Notifications[0];
        await viewModel.EnsureSubscriptionStateAsync(item);

        Task unmuting = viewModel.ToggleMuteCommand.ExecuteAsync(item);

        Assert.False(item.IsMuted);
        Assert.True(item.IsSubscribed);
        Assert.True(item.IsBusy);
        unmute.SetResult(NotificationTestData.Subscription(subscribed: false, ignored: false));
        await unmuting.WaitAsync(AsyncTestWait.HangGuard);

        Assert.False(item.IsMuted);
        Assert.False(item.IsSubscribed);
        Assert.Equal(["action=unmute result=success"], harness.Events("notifications.action.executed"));
    }

    [Fact]
    public async Task Mute_ShowsTheStateGitHubReturns()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1");
        harness.Service.Mute = static _ => Task.FromResult(NotificationTestData.Subscription(subscribed: true, ignored: true));
        NotificationViewItem item = viewModel.Notifications[0];

        await viewModel.ToggleMuteCommand.ExecuteAsync(item);

        Assert.True(item.IsMuted);
        Assert.True(item.IsSubscribed);
    }

    [Fact]
    public async Task FailedMuteMutation_RollsBackTruthfulStateAndReleasesPollBarrier()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1");
        harness.Service.Mute = static _ =>
            Task.FromException<GitHubNotificationSubscription>(new InvalidOperationException("offline"));
        NotificationViewItem item = viewModel.Notifications[0];
        await viewModel.EnsureSubscriptionStateAsync(item);

        await viewModel.ToggleMuteCommand.ExecuteAsync(item);

        Assert.True(item.IsSubscribed);
        Assert.False(item.IsMuted);
        Assert.True(item.IsSubscriptionStateKnown);
        Assert.False(item.IsBusy);
        Assert.False(harness.Inbox.HasActiveMutations);
        Assert.True(viewModel.IsErrorVisible);
        Assert.Equal("The notification subscription could not be updated.", viewModel.ErrorMessage);
        Assert.Equal(["action=mute result=error"], harness.Events("notifications.action.executed"));
    }

    [Fact]
    public async Task FailedFollow_RestoresTheStateAndShowsAnError()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1");
        harness.Service.Subscription = static _ => Task.FromResult<GitHubNotificationSubscription?>(
            NotificationTestData.Subscription(subscribed: false, ignored: true));
        harness.Service.Subscribe = static _ =>
            Task.FromException<GitHubNotificationSubscription>(new InvalidOperationException("offline"));
        NotificationViewItem item = viewModel.Notifications[0];

        await viewModel.ToggleSubscriptionCommand.ExecuteAsync(item);

        Assert.False(item.IsSubscribed);
        Assert.True(item.IsMuted);
        Assert.True(item.IsSubscriptionStateKnown);
        Assert.False(item.IsBusy);
        Assert.False(harness.Inbox.HasActiveMutations);
        Assert.Equal("The thread following state could not be updated.", viewModel.ErrorMessage);
        Assert.Equal(["action=follow result=error"], harness.Events("notifications.action.executed"));
    }

    [Fact]
    public async Task FailedUnsubscribe_RestoresTheStateAndShowsAnError()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1");
        harness.Service.Unsubscribe = static _ => Task.FromException(new InvalidOperationException("offline"));
        NotificationViewItem item = viewModel.Notifications[0];

        await viewModel.ToggleSubscriptionCommand.ExecuteAsync(item);

        Assert.True(item.IsSubscribed);
        Assert.False(item.IsMuted);
        Assert.Equal("The thread following state could not be updated.", viewModel.ErrorMessage);
        Assert.Equal(["action=unsubscribe result=error"], harness.Events("notifications.action.executed"));
    }

    [Fact]
    public async Task CancelledSubscriptionChanges_RestoreTheStateQuietly()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1", "2");
        harness.Service.Unsubscribe = static _ => Task.FromCanceled(new CancellationToken(canceled: true));
        harness.Service.Mute = static _ =>
            Task.FromCanceled<GitHubNotificationSubscription>(new CancellationToken(canceled: true));
        NotificationViewItem first = viewModel.Notifications[0];
        NotificationViewItem second = viewModel.Notifications[1];

        await viewModel.ToggleSubscriptionCommand.ExecuteAsync(first);
        await viewModel.ToggleMuteCommand.ExecuteAsync(second);

        Assert.True(first.IsSubscribed);
        Assert.False(second.IsMuted);
        Assert.True(second.IsSubscribed);
        Assert.False(viewModel.IsErrorVisible);
        Assert.False(harness.Inbox.HasActiveMutations);
        Assert.Equal(
            ["action=unsubscribe result=cancelled", "action=mute result=cancelled"],
            harness.Events("notifications.action.executed"));
    }
}
