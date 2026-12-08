using JitHub.Core.Services.Dashboard;
using JitHub.Core.ViewModels.Dashboard;
using Xunit;

namespace JitHub.Core.Tests.ViewModels.Dashboard;

public sealed class DashboardWidgetViewItemTests
{
    [Theory]
    [InlineData(DashboardWidgetIds.RecentActivity, false)]
    [InlineData(DashboardWidgetIds.Repositories, false)]
    [InlineData(DashboardWidgetIds.QuickActions, false)]
    [InlineData(DashboardWidgetIds.Overview, false)]
    [InlineData(DashboardWidgetIds.RecommendedRepositories, false)]
    [InlineData(DashboardWidgetIds.Notifications, true)]
    public void OnlyTheNotificationsWidget_HasViewAll(string id, bool expected)
    {
        DashboardWidgetViewItem item = new() { Id = id };

        Assert.Equal(expected, item.HasViewAll);
    }
}
