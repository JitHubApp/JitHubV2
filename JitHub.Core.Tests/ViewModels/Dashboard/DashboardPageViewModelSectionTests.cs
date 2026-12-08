using JitHub.Core.Models.GitHub.Activities;
using JitHub.Core.Models.GitHub.Notifications;
using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.Services.Dashboard;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Tests.TestSupport.Dashboard;
using JitHub.Core.ViewModels.Activities;
using JitHub.Core.ViewModels.Dashboard;
using Xunit;
using static JitHub.Core.Tests.TestSupport.Dashboard.DashboardTestData;

namespace JitHub.Core.Tests.ViewModels.Dashboard;

public sealed class DashboardPageViewModelSectionTests
{
    [Theory]
    [InlineData("octocat", "Mona", "Good afternoon, Mona", "Signed in as Mona (@octocat).")]
    [InlineData("octocat", null, "Good afternoon, octocat", "Signed in as @octocat.")]
    [InlineData("octocat", " ", "Good afternoon, octocat", "Signed in as @octocat.")]
    [InlineData("", "Mona", "Good afternoon, Mona", "GitHub profile details are not available yet.")]
    public async Task Snapshot_GreetsItsUser(string login, string? name, string greeting, string status)
    {
        DashboardPageHarness harness = new();

        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(user: User(login, name)));

        Assert.Equal(greeting, viewModel.GreetingText);
        Assert.Equal(status, viewModel.UserStatusText);
    }

    [Fact]
    public async Task Snapshot_WithoutAUser_GreetsADeveloper()
    {
        DashboardPageHarness harness = new();
        harness.Auth.AuthenticatedUser = User("viewer", "Signed In");

        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(user: null));

        Assert.Equal("Good afternoon, developer", viewModel.GreetingText);
        Assert.Equal("GitHub profile details are not available yet.", viewModel.UserStatusText);
    }

    [Fact]
    public async Task Metrics_AreShownInOrderAndKeepEachItemWhoseLabelStays()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(
            metrics: Section(new[] { Metric("Stars", "1"), Metric("Forks", "2") })));
        DashboardMetricViewItem forks = viewModel.Metrics[1];
        harness.Dashboard.Returns(Snapshot(metrics: Section(new[] { Metric("Forks", "3"), Metric("Issues", "4") })));

        await viewModel.RefreshDashboardAsync();

        Assert.Equal(["Forks=3", "Issues=4"], viewModel.Metrics.Select(static item => $"{item.Label}={item.Value}"));
        Assert.Same(forks, viewModel.Metrics[0]);
    }

    [Fact]
    public async Task Metrics_WithAnErrorAndNoNewValues_KeepTheCachedItems()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(
            metrics: Section(new[] { Metric("Stars", "1") })));
        harness.Dashboard.Returns(Snapshot(metrics: Section<DashboardMetricItem[]>([], CacheState.Error, error: "offline")));

        await viewModel.RefreshDashboardAsync();

        Assert.Equal(["Stars"], viewModel.Metrics.Select(static item => item.Label));
    }

    [Fact]
    public async Task Metrics_WithAnErrorAndNewValues_ShowTheNewValues()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(
            metrics: Section(new[] { Metric("Stars", "1") })));
        harness.Dashboard.Returns(Snapshot(metrics: Section(new[] { Metric("Forks", "2") }, CacheState.Error, error: "partial")));

        await viewModel.RefreshDashboardAsync();

        Assert.Equal(["Forks"], viewModel.Metrics.Select(static item => item.Label));
    }

    [Fact]
    public async Task Repositories_AreShownWithTheirCount()
    {
        DashboardPageHarness harness = new();

        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(repositories: Section(RepositoryList(3))));

        Assert.Equal(["owner/repo-1", "owner/repo-2", "owner/repo-3"], viewModel.RecentRepositories.Select(static card => card.FullName));
        Assert.True(viewModel.AreRepositoriesVisible);
        Assert.False(viewModel.IsRepositoriesEmptyStateVisible);
        Assert.Equal("Showing 3 repositories.", viewModel.RepositoryStatusText);
        Assert.All(viewModel.RecentRepositories, static card => Assert.NotNull(card.Command));
    }

    [Fact]
    public async Task Repositories_KeepEachCardWhoseNameStays()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(
            repositories: Section(new[] { Repository("owner/a", 1), Repository("owner/b", 2) })));
        DashboardRepositoryCardItem b = viewModel.RecentRepositories[1];
        GitHubRepository newB = Repository("owner/b", 2);
        harness.Dashboard.Returns(Snapshot(repositories: Section(new[] { newB, Repository("owner/c", 3) })));

        await viewModel.RefreshDashboardAsync();

        Assert.Equal(["owner/b", "owner/c"], viewModel.RecentRepositories.Select(static card => card.FullName));
        Assert.Same(b, viewModel.RecentRepositories[0]);
        Assert.Same(newB, b.Repository);
    }

    [Fact]
    public async Task Repositories_WithoutAName_AreKeyedById()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(
            repositories: Section(new[] { new GitHubRepository { Id = 5 }, new GitHubRepository { Id = 6 } })));
        DashboardRepositoryCardItem six = viewModel.RecentRepositories[1];
        harness.Dashboard.Returns(Snapshot(repositories: Section(new[] { new GitHubRepository { Id = 6 } })));

        await viewModel.RefreshDashboardAsync();

        Assert.Same(six, Assert.Single(viewModel.RecentRepositories));
    }

    [Theory]
    [InlineData(0, 1, false, false, "Showing 1 repository.")]
    [InlineData(0, 2, false, false, "Showing 2 repositories.")]
    [InlineData(0, 0, false, false, "No repositories available.")]
    [InlineData(0, 1, false, true, "Showing cached repository while refreshing.")]
    [InlineData(0, 0, false, true, "Showing cached repositories while refreshing.")]
    [InlineData(0, 0, true, false, "Could not load repositories.")]
    [InlineData(0, 0, true, true, "Could not load repositories.")]
    [InlineData(1, 0, true, false, "Showing cached repository. Refresh failed.")]
    [InlineData(2, 0, true, true, "Showing cached repositories. Refresh failed.")]
    public async Task RepositoryStatus_DescribesTheSection(int cached, int count, bool error, bool refreshing, string expected)
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(repositories: Section(RepositoryList(cached))));
        harness.Dashboard.Returns(Snapshot(repositories: Section(
            RepositoryList(count),
            error ? CacheState.Error : CacheState.Fresh,
            refreshing,
            error ? "offline" : null)));

        await viewModel.RefreshDashboardAsync();

        Assert.Equal(expected, viewModel.RepositoryStatusText);
        Assert.Equal(cached + count > 0, viewModel.AreRepositoriesVisible);
        Assert.Equal(cached + count == 0, viewModel.IsRepositoriesEmptyStateVisible);
    }

    [Fact]
    public async Task Recommendations_AreShownWithTheirCount()
    {
        DashboardPageHarness harness = new();

        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(
            recommendations: Section(RepositoryList(2, "other/rec"))));

        Assert.Equal(["other/rec-1", "other/rec-2"], viewModel.RecommendedRepositories.Select(static card => card.FullName));
        Assert.True(viewModel.AreRecommendationsVisible);
        Assert.False(viewModel.IsRecommendationsEmptyStateVisible);
        Assert.Equal("Showing 2 recommendations.", viewModel.RecommendationStatusText);
        Assert.Equal("Open or star repositories to improve recommendations.", viewModel.RecommendationEmptyStateMessage);
        Assert.Empty(viewModel.RecentRepositories);
    }

    [Fact]
    public async Task Recommendations_WithOneItem_UseTheSingular()
    {
        DashboardPageHarness harness = new();

        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(recommendations: Section(RepositoryList(1))));

        Assert.Equal("Showing 1 recommendation.", viewModel.RecommendationStatusText);
    }

    [Fact]
    public async Task Recommendations_WithAnError_SayTheyAreUnavailableOffline()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(
            recommendations: Section<GitHubRepository[]>([], CacheState.Error, error: "offline")));

        Assert.Equal("Recommendations are unavailable while GitHub is offline.", viewModel.RecommendationEmptyStateMessage);
        Assert.Equal("Could not load recommendations.", viewModel.RecommendationStatusText);
        Assert.True(viewModel.IsRecommendationsEmptyStateVisible);

        harness.Dashboard.Returns(Snapshot());
        await viewModel.RefreshDashboardAsync();

        Assert.Equal("Open or star repositories to improve recommendations.", viewModel.RecommendationEmptyStateMessage);
        Assert.Equal("No recommendations available.", viewModel.RecommendationStatusText);
    }

    [Fact]
    public async Task Recommendations_WithAnErrorAndNoNewData_KeepTheCachedCards()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(recommendations: Section(RepositoryList(2))));
        harness.Dashboard.Returns(Snapshot(recommendations: Section<GitHubRepository[]>([], CacheState.Error, error: "offline")));

        await viewModel.RefreshDashboardAsync();

        Assert.Equal(2, viewModel.RecommendedRepositories.Count);
        Assert.Equal("Showing cached recommendations. Refresh failed.", viewModel.RecommendationStatusText);
        Assert.True(viewModel.AreRecommendationsVisible);
    }

    [Fact]
    public async Task Activity_IsShownAsCards()
    {
        DashboardPageHarness harness = new();

        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(activity: Section(ActivityList(2))));

        Assert.Equal(["event-1", "event-2"], viewModel.RecentActivity.Select(static card => card.EventId));
        Assert.True(viewModel.AreActivityItemsVisible);
        Assert.False(viewModel.IsActivityEmptyStateVisible);
        Assert.Equal("Showing 2 activity items.", viewModel.ActivityStatusText);
    }

    [Fact]
    public async Task Activity_WithOneItem_UsesTheSingular()
    {
        DashboardPageHarness harness = new();

        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(activity: Section(ActivityList(1))));

        Assert.Equal("Showing 1 activity item.", viewModel.ActivityStatusText);
    }

    [Fact]
    public async Task Activity_KeepsEachCardWhoseEventStays()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(activity: Section(ActivityList(2))));
        ActivityCardViewModel second = viewModel.RecentActivity[1];
        harness.Dashboard.Returns(Snapshot(activity: Section(new[] { Activity("event-2", "owner/renamed"), Activity("event-3") })));

        await viewModel.RefreshDashboardAsync();

        Assert.Equal(["event-2", "event-3"], viewModel.RecentActivity.Select(static card => card.EventId));
        Assert.Same(second, viewModel.RecentActivity[0]);
        Assert.Equal("owner/repository", second.RepoDisplayName);
    }

    [Fact]
    public async Task Activity_WithoutAnEventId_ShowsNoCard()
    {
        // Current behavior, kept on purpose: an event without an id gets a different key for
        // its snapshot than for its card, so the new card is removed in the same pass.
        DashboardPageHarness harness = new();
        GitHubActivityEvent unnamed = Activity(string.Empty);

        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(activity: Section(new[] { unnamed, Activity("event-1") })));

        Assert.Equal(["event-1"], viewModel.RecentActivity.Select(static card => card.EventId));
        Assert.True(viewModel.AreActivityItemsVisible);
    }

    [Fact]
    public async Task Activity_WithAnErrorAndNoNewData_KeepsTheCachedCards()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(activity: Section(ActivityList(3))));
        harness.Dashboard.Returns(Snapshot(activity: Section<GitHubActivityEvent[]>([], CacheState.Error, error: "offline")));

        await viewModel.RefreshDashboardAsync();

        Assert.Equal(3, viewModel.RecentActivity.Count);
        Assert.Equal("Showing cached activity items. Refresh failed.", viewModel.ActivityStatusText);
    }

    [Fact]
    public async Task EmptySnapshot_ShowsEveryEmptyState()
    {
        DashboardPageHarness harness = new();

        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot());

        Assert.True(viewModel.IsActivityEmptyStateVisible && viewModel.IsRepositoriesEmptyStateVisible && viewModel.IsRecommendationsEmptyStateVisible && viewModel.IsNotificationsEmptyStateVisible);
        Assert.False(viewModel.AreActivityItemsVisible || viewModel.AreRepositoriesVisible || viewModel.AreRecommendationsVisible || viewModel.AreNotificationsVisible);
        Assert.Equal("No activity items available.", viewModel.ActivityStatusText);
        Assert.Equal("No notifications available.", viewModel.NotificationStatusText);
    }

    [Fact]
    public async Task Previews_ShowTheFirstItemsOfEachSection()
    {
        DashboardPageHarness harness = new();

        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(
            activity: Section(ActivityList(6)),
            repositories: Section(RepositoryList(6)),
            recommendations: Section(RepositoryList(6, "other/rec")),
            notifications: Section(NotificationList(5))));

        Assert.Equal(viewModel.RecentActivity.Take(4), viewModel.RecentActivityPreview);
        Assert.Equal(viewModel.RecentRepositories.Take(4), viewModel.RecentRepositoriesPreview);
        Assert.Equal(viewModel.RecommendedRepositories.Take(4), viewModel.RecommendedRepositoriesPreview);
        Assert.Equal(viewModel.Notifications.Take(3), viewModel.NotificationsPreview);
    }

    [Fact]
    public async Task RepositoryPreview_FollowsTheNumberOfColumns()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = harness.Create();
        viewModel.SetDashboardCardWidths(400);
        harness.Dashboard.Returns(Snapshot(repositories: Section(RepositoryList(6))));

        await viewModel.InitializeAsync();
        Assert.Equal(2, viewModel.RecentRepositoriesPreview.Count);

        viewModel.SetDashboardCardWidths(1000);
        Assert.Equal(4, viewModel.RecentRepositoriesPreview.Count);

        viewModel.SetDashboardCardWidths(500);
        Assert.Equal(viewModel.RecentRepositories.Take(2), viewModel.RecentRepositoriesPreview);
    }

    [Fact]
    public async Task Snapshot_RaisesTheRepositoryWidgetTitle()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = harness.Create();
        List<string?> changes = [];
        viewModel.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        await viewModel.RefreshDashboardAsync();

        Assert.Contains(nameof(DashboardPageViewModel.RepositoryWidgetTitle), changes);
    }

    [Fact]
    public async Task Snapshot_TracksEachSectionInOrder()
    {
        DashboardPageHarness harness = new();
        harness.Dashboard.Returns(Snapshot(
            metrics: Section<DashboardMetricItem[]>([], CacheState.Stale, error: "offline"),
            repositories: Section(RepositoryList(1), CacheState.Fresh),
            activity: Section<GitHubActivityEvent[]>([], CacheState.Miss),
            notifications: Section<GitHubNotificationThread[]>([], CacheState.Error, error: "scope", reconnect: true),
            recommendations: Section<GitHubRepository[]>([], CacheState.Refreshing, error: "offline")));

        await harness.Create().RefreshDashboardAsync();

        Assert.Equal(
            [
                "cache_state=Stale result=error section=overview source=home",
                "cache_state=Fresh result=success section=repositories source=home",
                "cache_state=Miss result=success section=activity source=home",
                "cache_state=Error result=reconnect section=notifications source=home",
                "cache_state=Refreshing result=error section=recommendations source=home"
            ],
            harness.Events("dashboard.section.loaded"));
    }

    [Fact]
    public async Task Notifications_WithAnErrorButNoReconnect_TrackAnError()
    {
        DashboardPageHarness harness = new();
        harness.Dashboard.Returns(Snapshot(
            notifications: Section<GitHubNotificationThread[]>([], CacheState.Error, error: "offline")));

        await harness.Create().RefreshDashboardAsync();

        Assert.Contains("cache_state=Error result=error section=notifications source=home", harness.Events("dashboard.section.loaded"));
    }
}
