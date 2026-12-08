using System.Net;
using CommunityToolkit.Mvvm.Input;
using JitHub.Core.Models.GitHub.Notifications;
using JitHub.Core.Services.Dashboard;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.GitHub.Transport;
using JitHub.Core.Tests.TestSupport.Dashboard;
using JitHub.Core.ViewModels.Dashboard;
using Xunit;
using static JitHub.Core.Tests.TestSupport.Dashboard.DashboardTestData;

namespace JitHub.Core.Tests.ViewModels.Dashboard;

public sealed class DashboardPageViewModelNotificationTests
{
    [Fact]
    public async Task Notification_IsShownWithItsTitleSourceReasonAndState()
    {
        DashboardPageHarness harness = new();

        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(notifications: Section(new[]
        {
            Notification("7", type: "PullRequest", title: "Fix the build", reason: "review_requested", repository: "owner/app")
        })));

        DashboardNotificationItem item = Assert.Single(viewModel.Notifications);
        Assert.Equal("7", item.Id);
        Assert.Equal("Fix the build", item.Title);
        Assert.Equal("PullRequest in owner/app", item.Subtitle);
        Assert.Equal("review requested · Updated recently", item.MetaText);
        Assert.Equal("\uE8EE", item.Glyph);
        Assert.True(item.IsUnread);
        Assert.NotNull(item.Command);
        Assert.True(viewModel.AreNotificationsVisible);
        Assert.False(viewModel.IsNotificationsEmptyStateVisible);
        Assert.Equal("Showing 1 notification.", viewModel.NotificationStatusText);
    }

    [Theory]
    [InlineData("Issue", "\uE8A5")]
    [InlineData("PullRequest", "\uE8EE")]
    [InlineData("Commit", "\uE7C1")]
    [InlineData("Release", "\uE896")]
    [InlineData(" Release ", "\uE896")]
    [InlineData("Discussion", "\uE8BD")]
    [InlineData(null, "\uE8BD")]
    public async Task NotificationGlyph_FollowsTheSubjectType(string? type, string glyph)
    {
        DashboardPageHarness harness = new();

        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(
            notifications: Section(new[] { Notification("1", type: type) })));

        Assert.Equal(glyph, viewModel.Notifications.Single().Glyph);
    }

    [Theory]
    [InlineData("Issue", "owner/app", "Issue in owner/app")]
    [InlineData("", "owner/app", "thread in owner/app")]
    [InlineData(null, "owner/app", "thread in owner/app")]
    [InlineData("Issue", "", "Issue")]
    [InlineData(" ", "", "thread")]
    public async Task NotificationSubtitle_NamesTheTypeAndRepository(string? type, string repository, string expected)
    {
        DashboardPageHarness harness = new();

        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(
            notifications: Section(new[] { Notification("1", type: type, repository: repository) })));

        Assert.Equal(expected, viewModel.Notifications.Single().Subtitle);
    }

    [Theory]
    [InlineData("team_mention", "team mention · Updated recently")]
    [InlineData("", "notification · Updated recently")]
    [InlineData(null, "notification · Updated recently")]
    public async Task NotificationMeta_SaysTheReason(string? reason, string expected)
    {
        DashboardPageHarness harness = new();

        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(
            notifications: Section(new[] { Notification("1", reason: reason) })));

        Assert.Equal(expected, viewModel.Notifications.Single().MetaText);
    }

    [Fact]
    public async Task NotificationMeta_SaysWhenItWasUpdated()
    {
        DashboardPageHarness harness = new();

        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(
            notifications: Section(new[] { Notification("1", updatedAt: DateTimeOffset.Now.AddHours(-3)) })));

        Assert.Equal("subscribed · Updated 3h ago", viewModel.Notifications.Single().MetaText);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task Notification_WithoutATitle_UsesTheFallback(string title)
    {
        DashboardPageHarness harness = new();

        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(
            notifications: Section(new[] { Notification("1", title: title) })));

        Assert.Equal("GitHub notification", viewModel.Notifications.Single().Title);
    }

    [Fact]
    public async Task Notification_WithoutAnId_IsKeyedByRepositoryTypeAndUrl()
    {
        DashboardPageHarness harness = new();
        GitHubNotificationThread thread = Notification(string.Empty, repository: "owner/app");
        thread.Subject.Url = "https://api.github.com/repos/owner/app/issues/1";

        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(notifications: Section(new[] { thread })));

        Assert.Equal("owner/app:Issue:https://api.github.com/repos/owner/app/issues/1", viewModel.Notifications.Single().Id);
    }

    [Fact]
    public async Task Notifications_UpdateEachItemInPlace()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(
            notifications: Section(new[] { Notification("1", title: "Old"), Notification("2") })));
        DashboardNotificationItem first = viewModel.Notifications[0];
        harness.Dashboard.Returns(Snapshot(notifications: Section(new[]
        {
            Notification("1", unread: false, type: "Release", title: "New", reason: "author", repository: "owner/other")
        })));

        await viewModel.RefreshDashboardAsync();

        Assert.Same(first, Assert.Single(viewModel.Notifications));
        Assert.Equal("New", first.Title);
        Assert.Equal("Release in owner/other", first.Subtitle);
        Assert.Equal("author · Updated recently", first.MetaText);
        Assert.Equal("\uE896", first.Glyph);
    }

    [Fact]
    public async Task Notifications_TakeANewReadStateOnlyAfterTheSharedStateIsApplied()
    {
        // Current behavior, kept on purpose: a refresh reads the shared read state before it
        // stores the new snapshot there, so the item keeps the earlier state until the next pass.
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(notifications: Section(new[] { Notification("1") })));
        DashboardNotificationItem first = viewModel.Notifications[0];
        harness.Dashboard.Returns(Snapshot(notifications: Section(new[] { Notification("1", unread: false) })));

        await viewModel.RefreshDashboardAsync();

        Assert.True(first.IsUnread);

        viewModel.ApplySharedNotificationReadStates();

        Assert.False(first.IsUnread);
    }

    [Fact]
    public async Task Notifications_ReadElsewhere_UpdateInPlaceOnTheNextRefresh()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(notifications: Section(new[] { Notification("1") })));
        DashboardNotificationItem first = viewModel.Notifications[0];
        List<string?> changes = [];
        first.PropertyChanged += (_, args) => changes.Add(args.PropertyName);
        harness.Inbox.SetReadState("42", "1", wasUnread: true, isUnread: false);

        await viewModel.RefreshDashboardAsync();

        Assert.Same(first, Assert.Single(viewModel.Notifications));
        Assert.False(first.IsUnread);
        Assert.Equal(["IsUnread"], changes);
    }

    [Fact]
    public async Task Notifications_ThatDidNotChange_RaiseNoChanges()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(notifications: Section(NotificationList(2))));
        List<string?> changes = [];
        foreach (DashboardNotificationItem item in viewModel.Notifications)
        {
            item.PropertyChanged += (_, args) => changes.Add(args.PropertyName);
        }

        harness.Dashboard.Returns(Snapshot(notifications: Section(NotificationList(2))));
        await viewModel.RefreshDashboardAsync();

        Assert.Empty(changes);
    }

    [Fact]
    public async Task Notifications_WithAnErrorAndNoNewData_KeepTheCachedItems()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(notifications: Section(NotificationList(2))));
        harness.Dashboard.Returns(Snapshot(
            notifications: Section<GitHubNotificationThread[]>([], CacheState.Error, error: "offline")));

        await viewModel.RefreshDashboardAsync();

        Assert.Equal(2, viewModel.Notifications.Count);
        Assert.Equal("Showing cached notifications. Refresh failed.", viewModel.NotificationStatusText);
        Assert.True(viewModel.AreNotificationsVisible);
    }

    [Fact]
    public async Task Notifications_UpdateTheSharedInboxCount()
    {
        DashboardPageHarness harness = new();

        await harness.CreateLoadedAsync(Snapshot(notifications: Section(new[]
        {
            Notification("1"), Notification("2"), Notification("3", unread: false)
        })));

        Assert.Equal(2, harness.Inbox.UnreadCount);
        Assert.False(harness.Inbox.IsPartial);
    }

    [Fact]
    public async Task Notifications_WithTenOrMoreThreads_AreAPartialCount()
    {
        DashboardPageHarness harness = new();
        GitHubNotificationThread[] threads = NotificationList(10);
        foreach (GitHubNotificationThread thread in threads.Skip(1))
        {
            thread.Unread = false;
        }

        await harness.CreateLoadedAsync(Snapshot(notifications: Section(threads)));

        Assert.Equal(1, harness.Inbox.UnreadCount);
        Assert.True(harness.Inbox.IsPartial);
    }

    [Fact]
    public async Task Notifications_ChangedDuringTheLoad_LeaveTheInboxAsTheChangeLeftIt()
    {
        DashboardPageHarness harness = new();
        TaskCompletionSource<DashboardHomeSnapshot> pending = harness.Dashboard.Hold();
        DashboardPageViewModel viewModel = harness.Create();
        Task refresh = viewModel.RefreshDashboardAsync();

        harness.Inbox.SetReadState("42", "9", wasUnread: false, isUnread: true);
        pending.SetResult(Snapshot(notifications: Section(NotificationList(3))));
        await refresh;

        Assert.Equal(3, viewModel.Notifications.Count);
        Assert.Equal(1, harness.Inbox.UnreadCount);
    }

    [Fact]
    public async Task Notifications_ArrivingWithoutAToken_LeaveTheInboxAlone()
    {
        DashboardPageHarness harness = new();
        harness.Dashboard.Snapshot = _ =>
        {
            harness.Auth.Token = static _ => null;
            return Task.FromResult(Snapshot(notifications: Section(NotificationList(3))));
        };

        DashboardPageViewModel viewModel = harness.Create();
        await viewModel.RefreshDashboardAsync();

        Assert.Equal(3, viewModel.Notifications.Count);
        Assert.Equal(0, harness.Inbox.UnreadCount);
    }

    [Fact]
    public async Task Notifications_ShowTheSharedReadState()
    {
        DashboardPageHarness harness = new();
        harness.Inbox.SetReadState("42", "2", wasUnread: true, isUnread: false);

        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(notifications: Section(NotificationList(2))));

        Assert.Equal([true, false], viewModel.Notifications.Select(static item => item.IsUnread));
    }

    [Fact]
    public async Task SharedReadStates_AreAppliedToLoadedItems()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(notifications: Section(NotificationList(2))));
        harness.Inbox.SetReadState("42", "2", wasUnread: true, isUnread: false);

        viewModel.ApplySharedNotificationReadStates();

        Assert.Equal([true, false], viewModel.Notifications.Select(static item => item.IsUnread));
    }

    [Fact]
    public async Task SharedReadStates_WithoutAToken_ChangeNothing()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(notifications: Section(NotificationList(2))));
        harness.Inbox.SetReadState("42", "2", wasUnread: true, isUnread: false);
        harness.Auth.Token = static _ => null;

        viewModel.ApplySharedNotificationReadStates();

        Assert.Equal([true, true], viewModel.Notifications.Select(static item => item.IsUnread));
    }

    [Fact]
    public async Task Notifications_NeedingReconnect_ShowTheBannerUntilTheyNoLongerDo()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(
            notifications: Section<GitHubNotificationThread[]>([], CacheState.Error, error: "scope", reconnect: true)));

        Assert.True(viewModel.IsReconnectBannerVisible);
        Assert.Equal("Reconnect GitHub to enable notification access.", viewModel.ReconnectBannerText);
        Assert.Equal("Reconnect GitHub to show notification data.", viewModel.NotificationStatusText);

        harness.Dashboard.Returns(Snapshot(notifications: Section(NotificationList(2))));
        await viewModel.RefreshDashboardAsync();

        Assert.False(viewModel.IsReconnectBannerVisible);
        Assert.Equal(string.Empty, viewModel.ReconnectBannerText);
        Assert.Equal("Showing 2 notifications.", viewModel.NotificationStatusText);
    }

    [Fact]
    public async Task OpeningAnUnreadNotification_ShowsItReadThenOpensItAndMarksItRead()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(notifications: Section(NotificationList(1))));
        DashboardNotificationItem item = viewModel.Notifications[0];
        bool? unreadWhenOpened = null;
        harness.Navigator.OnOpenNotification = () => unreadWhenOpened = item.IsUnread;

        await ((IAsyncRelayCommand)item.Command!).ExecuteAsync(null);

        Assert.Equal([42L], harness.Auth.TokenRequests);
        Assert.Equal(["mark-read 42 1"], harness.NotificationQueries.ThreadRequests);
        Assert.Equal(["OpenNotification 1 home"], harness.Navigator.Calls);
        Assert.False(unreadWhenOpened);
        Assert.False(item.IsUnread);
        Assert.Equal(0, harness.Inbox.UnreadCount);
        Assert.False(harness.Inbox.HasActiveMutations);
    }

    [Fact]
    public async Task OpeningANotification_WhenMarkingReadFails_SaysSoAndShowsItUnreadAgain()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(notifications: Section(NotificationList(1))));
        DashboardNotificationItem item = viewModel.Notifications[0];
        harness.NotificationQueries.MarkRead = static _ =>
            Task.FromException(new GitHubApiException(HttpStatusCode.Forbidden, "denied"));

        await ((IAsyncRelayCommand)item.Command!).ExecuteAsync(null);

        Assert.Equal(["OpenNotification 1 home"], harness.Navigator.Calls);
        Assert.True(item.IsUnread);
        Assert.Equal("The notification opened, but GitHub could not mark it as read.", viewModel.NotificationStatusText);
        Assert.Equal(1, harness.Inbox.UnreadCount);
    }

    [Fact]
    public async Task OpeningAReadNotification_OnlyOpensIt()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(
            notifications: Section(new[] { Notification("1", unread: false) })));

        await ((IAsyncRelayCommand)viewModel.Notifications[0].Command!).ExecuteAsync(null);

        Assert.Empty(harness.NotificationQueries.ThreadRequests);
        Assert.Equal(["OpenNotification 1 home"], harness.Navigator.Calls);
    }

    [Fact]
    public async Task OpeningANotification_WithoutAToken_OnlyOpensIt()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(notifications: Section(NotificationList(1))));
        harness.Auth.Token = static _ => null;

        await ((IAsyncRelayCommand)viewModel.Notifications[0].Command!).ExecuteAsync(null);

        Assert.Empty(harness.NotificationQueries.ThreadRequests);
        Assert.Equal(["OpenNotification 1 home"], harness.Navigator.Calls);
        Assert.True(viewModel.Notifications[0].IsUnread);
    }

    [Fact]
    public async Task OpeningANotification_UsesTheSignedInAccountsPartition()
    {
        DashboardPageHarness harness = new();
        harness.Auth.AuthenticatedUser = User(id: 7);
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(notifications: Section(NotificationList(1))));

        await ((IAsyncRelayCommand)viewModel.Notifications[0].Command!).ExecuteAsync(null);

        Assert.Equal([7L], harness.Auth.TokenRequests);
        Assert.Equal(["mark-read 7 1"], harness.NotificationQueries.ThreadRequests);
    }
}
