using System.Net;
using CommunityToolkit.Mvvm.Input;
using JitHub.Core.Services.Authentication;
using JitHub.Core.Services.Dashboard;
using JitHub.Core.Services.GitHub.Transport;
using JitHub.Core.Services.Localization;
using JitHub.Core.Tests.TestSupport.Dashboard;
using JitHub.Core.ViewModels.Dashboard;
using Xunit;
using static JitHub.Core.Tests.TestSupport.Dashboard.DashboardTestData;

namespace JitHub.Core.Tests.ViewModels.Dashboard;

/// <summary>
/// Checks that the Home dashboard reads its visible text from the app resources,
/// using a lookup that returns each key in brackets.
/// </summary>
public sealed class DashboardPageViewModelTextTests
{
    [Fact]
    public void StartingText_ComesFromTheResources()
    {
        using IDisposable restore = UseKeyLookup();

        DashboardPageViewModel viewModel = new DashboardPageHarness().Create();

        Assert.Equal("[Dashboard/Greeting/Default]", viewModel.GreetingText);
        Assert.Equal("[Dashboard/Status/ProfileUnavailable]", viewModel.UserStatusText);
        Assert.Equal("[Dashboard/Status/Ready]", viewModel.DashboardStatusText);
        Assert.Equal("[Dashboard/Status/NotificationsReady]", viewModel.NotificationStatusText);
        Assert.Equal("[Dashboard/Widget/RecentActivity]", viewModel.RecentActivityTitle);
        Assert.Equal("[Dashboard/Empty/NotificationsTitle]", viewModel.NotificationsEmptyStateTitle);
        Assert.Equal("[Dashboard/Widget/Overview]", viewModel.MainWidgets.Concat(viewModel.SideWidgets).Single(static widget => widget.Id == DashboardWidgetIds.Overview).Title);
        Assert.Equal("[Dashboard/QuickAction/MyIssues]", viewModel.QuickActions.Single(static action => action.Id == "my_issues").Title);
    }

    [Fact]
    public async Task LoadedText_ComesFromTheResources()
    {
        using IDisposable restore = UseKeyLookup();
        DashboardPageHarness harness = new();

        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(user: User(), notifications: Section(NotificationList(1))));

        Assert.Equal("[Dashboard/Greeting/NamedFormat]", viewModel.GreetingText);
        Assert.Equal("[Dashboard/Status/SignedInNameFormat]", viewModel.UserStatusText);
        Assert.Equal("[Dashboard/Status/Current]", viewModel.DashboardStatusText);
        Assert.Equal("[Dashboard/Status/SectionCountFormat]", viewModel.NotificationStatusText);
        Assert.Equal("[Dashboard/Status/SectionEmptyFormat]", viewModel.ActivityStatusText);
    }

    [Theory]
    [InlineData(AuthSessionRecoveryState.Offline, "[Dashboard/Status/OfflineRecovery]")]
    [InlineData(AuthSessionRecoveryState.None, "[Dashboard/Status/AuthenticationUnavailable]")]
    public async Task MissingTokenText_ComesFromTheResources(AuthSessionRecoveryState state, string expected)
    {
        using IDisposable restore = UseKeyLookup();
        DashboardPageHarness harness = new();
        harness.Auth.Token = static _ => null;
        harness.Auth.RecoveryState = state;
        DashboardPageViewModel viewModel = harness.Create();

        await viewModel.RefreshDashboardAsync();

        Assert.Equal(expected, viewModel.DashboardStatusText);
    }

    [Fact]
    public async Task RefreshFailureText_ComesFromTheResources()
    {
        using IDisposable restore = UseKeyLookup();
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(repositories: Section(RepositoryList(1))));

        harness.Dashboard.Snapshot = static _ => Task.FromException<DashboardHomeSnapshot>(new HttpRequestException("offline"));
        await viewModel.RefreshDashboardAsync();
        Assert.Equal("[Dashboard/Status/RefreshFailedCached]", viewModel.DashboardStatusText);

        harness.Dashboard.Snapshot = static _ => Task.FromException<DashboardHomeSnapshot>(new GitHubAuthenticationException("expired"));
        await viewModel.RefreshDashboardAsync();
        Assert.Equal("[Dashboard/Status/AuthenticationInvalid]", viewModel.DashboardStatusText);
    }

    [Fact]
    public async Task MarkReadFailureText_ComesFromTheResources()
    {
        using IDisposable restore = UseKeyLookup();
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(notifications: Section(NotificationList(1))));
        harness.NotificationQueries.MarkRead = static _ =>
            Task.FromException(new GitHubApiException(HttpStatusCode.Forbidden, "denied"));

        await ((IAsyncRelayCommand)viewModel.Notifications[0].Command!).ExecuteAsync(null);

        Assert.Equal("[Dashboard/Notification/MarkReadFailed]", viewModel.NotificationStatusText);
    }

    private static IDisposable UseKeyLookup() =>
        LocalizedResourceText.OverrideResourceLookupFactoryForTests(
            static () => static (key, _) => $"[{key}]");
}
