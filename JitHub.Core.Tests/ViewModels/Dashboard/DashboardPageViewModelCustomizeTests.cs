using JitHub.Core.Services.Dashboard;
using JitHub.Core.Tests.TestSupport.Dashboard;
using JitHub.Core.ViewModels.Dashboard;
using Xunit;

namespace JitHub.Core.Tests.ViewModels.Dashboard;

public sealed class DashboardPageViewModelCustomizeTests
{
    [Fact]
    public void OpeningCustomize_ListsEveryWidgetWithItsRailAndVisibility()
    {
        DashboardPageHarness harness = new();
        harness.Layouts.Save(new DashboardWidgetLayout(
            1,
            [DashboardWidgetIds.RecentActivity, DashboardWidgetIds.Repositories],
            [DashboardWidgetIds.Overview, DashboardWidgetIds.Notifications],
            [DashboardWidgetIds.QuickActions, DashboardWidgetIds.RecommendedRepositories]));
        DashboardPageViewModel viewModel = harness.Create();

        viewModel.OpenCustomizeCommand.Execute(null);

        Assert.Equal(
            [
                "recent_activity|Recent activity|\uE9D9|main|True",
                "repositories|Recent repositories|\uE8B7|main|True",
                "overview|Overview|\uE9D2|side|True",
                "notifications|Notifications|\uEA8F|side|True",
                "quick_actions|Quick actions|\uE8A7|main|False",
                "recommended_repositories|Recommended repositories|\uE734|main|False"
            ],
            viewModel.CustomizeItems.Select(static item => $"{item.Id}|{item.Title}|{item.Glyph}|{item.Rail}|{item.IsVisible}"));
        Assert.True(viewModel.IsCustomizeDialogOpen);
        Assert.Equal(["result=opened source=home"], harness.Events("dashboard.customize.opened"));
    }

    [Fact]
    public void OpeningCustomizeAgain_StartsFromTheCurrentLayout()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = harness.Create();
        viewModel.OpenCustomizeCommand.Execute(null);
        DashboardWidgetCustomizeItem first = viewModel.CustomizeItems[0];
        first.ToggleVisibilityCommand!.Execute(null);
        viewModel.CancelCustomizeCommand.Execute(null);

        viewModel.OpenCustomizeCommand.Execute(null);

        Assert.Equal(6, viewModel.CustomizeItems.Count);
        Assert.NotSame(first, viewModel.CustomizeItems[0]);
        Assert.All(viewModel.CustomizeItems, static item => Assert.True(item.IsVisible));
    }

    [Fact]
    public void ToggleVisibility_FlipsTheWidgetAndTracksEachChange()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = harness.Create();
        viewModel.OpenCustomizeCommand.Execute(null);
        DashboardWidgetCustomizeItem item = viewModel.CustomizeItems[0];

        item.ToggleVisibilityCommand!.Execute(null);
        Assert.False(item.IsVisible);
        item.ToggleVisibilityCommand.Execute(null);
        Assert.True(item.IsVisible);

        Assert.Equal(
            ["result=hidden source=home widget=recent_activity", "result=shown source=home widget=recent_activity"],
            harness.Events("dashboard.widget.toggled"));
    }

    [Fact]
    public void MoveUpAndDown_ReorderTheListWithinItsEnds()
    {
        DashboardPageViewModel viewModel = new DashboardPageHarness().Create();
        viewModel.OpenCustomizeCommand.Execute(null);
        DashboardWidgetCustomizeItem repositories = viewModel.CustomizeItems[1];
        DashboardWidgetCustomizeItem notifications = viewModel.CustomizeItems[5];

        repositories.MoveUpCommand!.Execute(null);
        repositories.MoveUpCommand.Execute(null);
        notifications.MoveDownCommand!.Execute(null);
        notifications.MoveUpCommand!.Execute(null);

        Assert.Equal(
            [
                DashboardWidgetIds.Repositories, DashboardWidgetIds.RecentActivity, DashboardWidgetIds.QuickActions,
                DashboardWidgetIds.Overview, DashboardWidgetIds.Notifications, DashboardWidgetIds.RecommendedRepositories
            ],
            viewModel.CustomizeItems.Select(static item => item.Id));
    }

    [Fact]
    public void MovingAnItemFromAnEarlierList_DoesNothing()
    {
        DashboardPageViewModel viewModel = new DashboardPageHarness().Create();
        viewModel.OpenCustomizeCommand.Execute(null);
        DashboardWidgetCustomizeItem stale = viewModel.CustomizeItems[2];
        viewModel.ResetCustomizeCommand.Execute(null);

        stale.MoveUpCommand!.Execute(null);

        Assert.Equal(DashboardWidgetIds.QuickActions, viewModel.CustomizeItems[2].Id);
        Assert.NotSame(stale, viewModel.CustomizeItems[2]);
    }

    [Fact]
    public void ToggleRail_MovesTheWidgetBetweenRails()
    {
        DashboardPageViewModel viewModel = new DashboardPageHarness().Create();
        viewModel.OpenCustomizeCommand.Execute(null);
        DashboardWidgetCustomizeItem item = viewModel.CustomizeItems[0];

        item.ToggleRailCommand!.Execute(null);
        Assert.Equal(("side", "Side rail", "Move to main"), (item.Rail, item.RailLabel, item.ToggleRailLabel));
        item.ToggleRailCommand.Execute(null);
        Assert.Equal(("main", "Main rail", "Move to side"), (item.Rail, item.RailLabel, item.ToggleRailLabel));
    }

    [Fact]
    public void SavingCustomize_SavesTheLayoutAndRebuildsTheWidgets()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = harness.Create();
        viewModel.OpenCustomizeCommand.Execute(null);
        viewModel.CustomizeItems[1].MoveUpCommand!.Execute(null);
        viewModel.CustomizeItems.Single(static item => item.Id == DashboardWidgetIds.Overview).ToggleRailCommand!.Execute(null);
        viewModel.CustomizeItems.Single(static item => item.Id == DashboardWidgetIds.Notifications).ToggleVisibilityCommand!.Execute(null);

        viewModel.SaveCustomizeCommand.Execute(null);

        string[] main =
        [
            DashboardWidgetIds.Repositories, DashboardWidgetIds.RecentActivity, DashboardWidgetIds.QuickActions, DashboardWidgetIds.Overview
        ];
        Assert.Equal(main, viewModel.MainWidgets.Select(static widget => widget.Id));
        Assert.Equal([DashboardWidgetIds.RecommendedRepositories], viewModel.SideWidgets.Select(static widget => widget.Id));
        DashboardWidgetLayout saved = new DashboardWidgetLayoutService(harness.Settings).Load();
        Assert.Equal(main, saved.MainWidgetIds);
        Assert.Equal([DashboardWidgetIds.RecommendedRepositories], saved.SideWidgetIds);
        Assert.Equal([DashboardWidgetIds.Notifications], saved.HiddenWidgetIds);
        Assert.False(viewModel.IsCustomizeDialogOpen);
        Assert.Equal(["result=success source=home"], harness.Events("dashboard.customize.saved"));
    }

    [Fact]
    public void SavingCustomize_ThenOpeningIt_StartsFromTheSavedLayout()
    {
        DashboardPageViewModel viewModel = new DashboardPageHarness().Create();
        viewModel.OpenCustomizeCommand.Execute(null);
        viewModel.CustomizeItems[0].ToggleVisibilityCommand!.Execute(null);
        viewModel.SaveCustomizeCommand.Execute(null);

        viewModel.OpenCustomizeCommand.Execute(null);

        DashboardWidgetCustomizeItem hidden = viewModel.CustomizeItems.Single(static item => !item.IsVisible);
        Assert.Equal(DashboardWidgetIds.RecentActivity, hidden.Id);
        Assert.Equal(DashboardWidgetIds.RecentActivity, viewModel.CustomizeItems[^1].Id);
    }

    [Fact]
    public void CancellingCustomize_KeepsTheLayout()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = harness.Create();
        viewModel.OpenCustomizeCommand.Execute(null);
        viewModel.CustomizeItems[0].ToggleVisibilityCommand!.Execute(null);

        viewModel.CancelCustomizeCommand.Execute(null);

        Assert.False(viewModel.IsCustomizeDialogOpen);
        Assert.False(harness.Settings.Contains(DashboardWidgetLayoutService.SettingKey));
        Assert.Equal(3, viewModel.MainWidgets.Count);
        Assert.Empty(harness.Events("dashboard.customize.saved"));
    }

    [Fact]
    public void ResettingCustomize_StagesTheDefaultLayoutWithoutSaving()
    {
        DashboardPageHarness harness = new();
        harness.Layouts.Save(new DashboardWidgetLayout(
            1,
            [DashboardWidgetIds.Notifications],
            [DashboardWidgetIds.RecentActivity],
            [DashboardWidgetIds.Overview]));
        DashboardPageViewModel viewModel = harness.Create();
        viewModel.OpenCustomizeCommand.Execute(null);

        viewModel.ResetCustomizeCommand.Execute(null);

        Assert.Equal(
            [
                "recent_activity|main|True", "repositories|main|True", "quick_actions|main|True",
                "overview|side|True", "recommended_repositories|side|True", "notifications|side|True"
            ],
            viewModel.CustomizeItems.Select(static item => $"{item.Id}|{item.Rail}|{item.IsVisible}"));
        Assert.True(viewModel.IsCustomizeDialogOpen);
        Assert.Equal([DashboardWidgetIds.Notifications], new DashboardWidgetLayoutService(harness.Settings).Load().MainWidgetIds.Take(1));
        Assert.Equal(DashboardWidgetIds.Notifications, viewModel.MainWidgets[0].Id);
        Assert.Equal(["result=staged source=home"], harness.Events("dashboard.customize.reset"));
    }

    [Theory]
    [InlineData(true, "success")]
    [InlineData(false, "rejected")]
    public void ViewAllNotifications_OpensTheNotificationsPage(bool accepts, string result)
    {
        DashboardPageHarness harness = new();
        harness.Navigator.Accepts = accepts;
        DashboardPageViewModel viewModel = harness.Create();

        viewModel.SideWidgets.Single(static widget => widget.Id == DashboardWidgetIds.Notifications).ViewAllCommand!.Execute(null);

        Assert.Equal(["TryOpenNotificationsPage"], harness.Navigator.Calls);
        Assert.Equal([$"result={result} source=home widget=notifications"], harness.Events("dashboard.widget.view_all.clicked"));
    }

    [Theory]
    [InlineData(DashboardWidgetIds.RecentActivity)]
    [InlineData(DashboardWidgetIds.Repositories)]
    [InlineData(DashboardWidgetIds.QuickActions)]
    [InlineData(DashboardWidgetIds.Overview)]
    [InlineData(DashboardWidgetIds.RecommendedRepositories)]
    public void ViewAll_OnOtherWidgets_IsUnavailable(string id)
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = harness.Create();

        viewModel.MainWidgets.Concat(viewModel.SideWidgets).Single(widget => widget.Id == id).ViewAllCommand!.Execute(null);

        Assert.Empty(harness.Navigator.Calls);
        Assert.Equal([$"result=unavailable source=home widget={id}"], harness.Events("dashboard.widget.view_all.clicked"));
    }

    [Fact]
    public void ViewAll_WhenTheShellFails_TracksTheErrorAndRethrows()
    {
        DashboardPageHarness harness = new();
        harness.Navigator.Failure = new InvalidOperationException("shell");
        DashboardPageViewModel viewModel = harness.Create();
        DashboardWidgetViewItem widget = viewModel.SideWidgets.Single(static widget => widget.Id == DashboardWidgetIds.Notifications);

        Assert.Throws<InvalidOperationException>(() => widget.ViewAllCommand!.Execute(null));

        Assert.Equal(["result=error source=home widget=notifications"], harness.Events("dashboard.widget.view_all.clicked"));
    }

    [Fact]
    public void SavedWidgets_KeepWorkingViewAll()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = harness.Create();
        viewModel.OpenCustomizeCommand.Execute(null);
        viewModel.SaveCustomizeCommand.Execute(null);

        viewModel.SideWidgets.Single(static widget => widget.Id == DashboardWidgetIds.Notifications).ViewAllCommand!.Execute(null);

        Assert.Equal(["TryOpenNotificationsPage"], harness.Navigator.Calls);
    }
}
