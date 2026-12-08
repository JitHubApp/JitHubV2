using JitHub.Core.Services.Dashboard;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.ViewModels.Dashboard;
using Xunit;

namespace JitHub.Core.Tests.ViewModels.Dashboard;

public sealed class DashboardMetricViewItemTests
{
    [Theory]
    [InlineData(DashboardMetricIds.Repositories, "DashboardOverviewMetricRepositories")]
    [InlineData(DashboardMetricIds.Issues, "DashboardOverviewMetricIssues")]
    [InlineData(DashboardMetricIds.PullRequests, "DashboardOverviewMetricPullRequests")]
    [InlineData(DashboardMetricIds.Followers, "DashboardOverviewMetricFollowers")]
    [InlineData("", "")]
    [InlineData("stars", "")]
    public void TransitionId_FollowsTheMetricIdNotItsLabel(string id, string expected)
    {
        DashboardMetricViewItem item = new()
        {
            Metric = new DashboardMetricItem("Repositories", "12", "Public", "glyph", CacheState.Fresh, id)
        };

        Assert.Equal(expected, item.TransitionId);
    }

    [Fact]
    public void ChangingTheMetric_RaisesEveryDerivedProperty()
    {
        DashboardMetricViewItem item = new();
        List<string?> changes = [];
        item.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        item.Metric = new DashboardMetricItem("Issues", "3", "Open", "glyph", CacheState.Stale, DashboardMetricIds.Issues);

        Assert.Equal(
            ["Label", "Value", "Caption", "Glyph", "CacheStateText", "AutomationName", "TransitionId", "Metric"],
            changes);
        Assert.Equal("Issues: 3", item.AutomationName);
        Assert.Equal("Stale", item.CacheStateText);
    }
}
