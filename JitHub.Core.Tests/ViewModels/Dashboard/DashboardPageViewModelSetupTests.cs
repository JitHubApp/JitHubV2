using JitHub.Core.Services.Dashboard;
using JitHub.Core.Tests.TestSupport.Dashboard;
using JitHub.Core.ViewModels.Dashboard;
using Xunit;

namespace JitHub.Core.Tests.ViewModels.Dashboard;

public sealed class DashboardPageViewModelSetupTests
{
    [Fact]
    public void NewViewModel_WithoutASavedLayout_ShowsTheDefaultWidgets()
    {
        DashboardPageHarness harness = new();

        DashboardPageViewModel viewModel = harness.Create();

        Assert.Equal(
            [DashboardWidgetIds.RecentActivity, DashboardWidgetIds.Repositories, DashboardWidgetIds.QuickActions],
            viewModel.MainWidgets.Select(static widget => widget.Id));
        Assert.Equal(
            [DashboardWidgetIds.Overview, DashboardWidgetIds.RecommendedRepositories, DashboardWidgetIds.Notifications],
            viewModel.SideWidgets.Select(static widget => widget.Id));
        Assert.All(viewModel.MainWidgets.Concat(viewModel.SideWidgets), widget => Assert.Same(viewModel, widget.Dashboard));
    }

    [Fact]
    public void NewViewModel_ShowsTheSavedLayoutsWidgets()
    {
        DashboardPageHarness harness = new();
        harness.Layouts.Save(new DashboardWidgetLayout(
            1,
            [DashboardWidgetIds.Notifications, DashboardWidgetIds.RecentActivity],
            [DashboardWidgetIds.QuickActions],
            [DashboardWidgetIds.Overview]));

        DashboardPageViewModel viewModel = harness.Create();

        Assert.Equal(
            [DashboardWidgetIds.Notifications, DashboardWidgetIds.RecentActivity, DashboardWidgetIds.Repositories],
            viewModel.MainWidgets.Select(static widget => widget.Id));
        Assert.Equal(
            [DashboardWidgetIds.QuickActions, DashboardWidgetIds.RecommendedRepositories],
            viewModel.SideWidgets.Select(static widget => widget.Id));
    }

    [Theory]
    [InlineData(DashboardWidgetIds.RecentActivity, "Recent activity", "\uE9D9", 430)]
    [InlineData(DashboardWidgetIds.Repositories, "Recent repositories", "\uE8B7", 370)]
    [InlineData(DashboardWidgetIds.QuickActions, "Quick actions", "\uE8A7", 220)]
    [InlineData(DashboardWidgetIds.Overview, "Overview", "\uE9D2", 300)]
    [InlineData(DashboardWidgetIds.RecommendedRepositories, "Recommended repositories", "\uE734", 380)]
    [InlineData(DashboardWidgetIds.Notifications, "Notifications", "\uEA8F", 300)]
    public void Widget_HasTheTitleGlyphAndHeightForItsId(string id, string title, string glyph, double height)
    {
        DashboardPageViewModel viewModel = new DashboardPageHarness().Create();

        DashboardWidgetViewItem widget = viewModel.MainWidgets.Concat(viewModel.SideWidgets).Single(item => item.Id == id);

        Assert.Equal(title, widget.Title);
        Assert.Equal(string.Empty, widget.Subtitle);
        Assert.Equal(glyph, widget.Glyph);
        Assert.Equal(height, widget.Height);
        Assert.NotNull(widget.ViewAllCommand);
    }

    [Fact]
    public void NewViewModel_ListsTheFiveQuickActions()
    {
        DashboardPageViewModel viewModel = new DashboardPageHarness().Create();

        Assert.Equal(
            [
                "new_repository|New Repository|Create a repository|\uE8F4|Success",
                "search_repositories|Search Repositories|Find repositories|\uE721|Accent",
                "manage_repositories|Manage Repositories|Open repository management|\uE8B7|Gold",
                "my_issues|My Issues|Issues involving you|\uE8A5|Warning",
                "my_pull_requests|My Pull Requests|Pull requests involving you|\uE8EE|Purple"
            ],
            viewModel.QuickActions.Select(static action =>
                $"{action.Id}|{action.Title}|{action.Subtitle}|{action.Glyph}|{action.Tone}"));
        Assert.All(viewModel.QuickActions, static action => Assert.NotNull(action.Command));
    }

    [Fact]
    public void NewViewModel_StartsEmptyWithTheDefaultText()
    {
        DashboardPageHarness harness = new();

        DashboardPageViewModel viewModel = harness.Create();

        Assert.Equal("Good afternoon", viewModel.GreetingText);
        Assert.Equal("GitHub profile details are not available yet.", viewModel.UserStatusText);
        Assert.Equal("Home is ready.", viewModel.DashboardStatusText);
        Assert.Equal("Activity is ready.", viewModel.ActivityStatusText);
        Assert.Equal("Repositories are ready.", viewModel.RepositoryStatusText);
        Assert.Equal("Recommendations are ready.", viewModel.RecommendationStatusText);
        Assert.Equal("Open or star repositories to improve recommendations.", viewModel.RecommendationEmptyStateMessage);
        Assert.Equal("Notifications are ready.", viewModel.NotificationStatusText);
        Assert.Equal("Reconnect GitHub to enable notification access.", viewModel.ReconnectBannerText);
        Assert.False(viewModel.IsReconnectBannerVisible);
        Assert.False(viewModel.IsDashboardRefreshing);
        Assert.False(viewModel.IsActivityLoading || viewModel.IsRepositoryLoading || viewModel.IsRecommendationLoading || viewModel.IsNotificationLoading);
        Assert.False(viewModel.AreActivityItemsVisible || viewModel.AreRepositoriesVisible || viewModel.AreRecommendationsVisible || viewModel.AreNotificationsVisible);
        Assert.True(viewModel.IsActivityEmptyStateVisible && viewModel.IsRepositoriesEmptyStateVisible && viewModel.IsRecommendationsEmptyStateVisible && viewModel.IsNotificationsEmptyStateVisible);
        Assert.Equal(318, viewModel.RepositoryCardWidth);
        Assert.Equal(124, viewModel.QuickActionCardWidth);
        Assert.True(viewModel.IsSideRailExpanded);
        Assert.False(viewModel.IsSideRailCompact || viewModel.IsSideRailDrawerOpen || viewModel.IsCustomizeDialogOpen);
        Assert.Empty(viewModel.Metrics);
        Assert.Empty(viewModel.CustomizeItems);
        Assert.Empty(harness.Dashboard.Requests);
        Assert.Empty(harness.Telemetry.Events);
    }

    [Fact]
    public void Titles_AreTheWidgetAndEmptyStateText()
    {
        DashboardPageViewModel viewModel = new DashboardPageHarness().Create();

        Assert.Equal(
            [
                "Recent activity", "Recent repositories", "Recommended repositories", "Latest notifications",
                "Overview", "Quick actions", "Recent repositories",
                "No activity available.", "Cached activity will appear here after GitHub returns events.",
                "No repositories available.", "Recent repositories will appear here after GitHub returns them.",
                "No recommendations yet.", "Recommendations need recent or starred repository signals.",
                "No notifications.", "Unread GitHub notifications will appear here."
            ],
            [
                viewModel.RecentActivityTitle, viewModel.RecentRepositoriesTitle, viewModel.RecommendedRepositoriesTitle,
                viewModel.NotificationsTitle, viewModel.OverviewTitle, viewModel.QuickActionsTitle, viewModel.RepositoryWidgetTitle,
                viewModel.ActivityEmptyStateTitle, viewModel.ActivityEmptyStateDescription,
                viewModel.RepositoriesEmptyStateTitle, viewModel.RepositoriesEmptyStateDescription,
                viewModel.RecommendationsEmptyStateTitle, viewModel.RecommendationsEmptyStateDescription,
                viewModel.NotificationsEmptyStateTitle, viewModel.NotificationsEmptyStateDescription
            ]);
    }
}
