using System.Net;
using JitHub.Core.Helpers;
using JitHub.Core.Models.GitHub.Activities;
using JitHub.Core.Models.GitHub.Notifications;
using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.Services.Authentication;
using JitHub.Core.Services.Dashboard;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.GitHub.Transport;
using JitHub.Core.Tests.TestSupport;
using JitHub.Core.Tests.TestSupport.Dashboard;
using JitHub.Core.ViewModels.Dashboard;
using Xunit;
using static JitHub.Core.Tests.TestSupport.Dashboard.DashboardTestData;

namespace JitHub.Core.Tests.ViewModels.Dashboard;

public sealed class DashboardPageViewModelRefreshTests
{
    private const string Unavailable = "GitHub authentication is no longer available. Please sign in again.";

    [Fact]
    public async Task Initialize_TracksTheOpenAndLoadsOnlyOnce()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();
        await viewModel.InitializeAsync();

        Assert.Single(harness.Dashboard.Requests);
        Assert.Equal(["source=home"], harness.Events("dashboard.opened"));
        Assert.Equal(["dashboard.opened", "dashboard.refresh.started"], harness.EventNames().Take(2));
    }

    [Fact]
    public async Task Initialize_PassesItsCancellationTokenToTheLoad()
    {
        DashboardPageHarness harness = new();
        using CancellationTokenSource cancellation = new();

        await harness.Create().InitializeAsync(cancellation.Token);

        Assert.Equal(cancellation.Token, harness.Dashboard.Requests.Single().CancellationToken);
    }

    [Fact]
    public async Task Refresh_AsksForTheSignedInUsersTokenAndSnapshot()
    {
        DashboardPageHarness harness = new();
        harness.Auth.AuthenticatedUser = User(id: 7);
        harness.Accounts.UserId = 42;

        await harness.Create().RefreshDashboardAsync();

        Assert.Equal([7L], harness.Auth.TokenRequests);
        DashboardSnapshotRequest request = Assert.Single(harness.Dashboard.Requests);
        Assert.Equal("token", request.AccessToken);
        Assert.Equal("7", request.UserId);
        Assert.Same(harness.Auth.AuthenticatedUser, request.User);
    }

    [Fact]
    public async Task Refresh_WithoutASignedInUser_UsesTheSavedAccountAndRefreshesTheUser()
    {
        DashboardPageHarness harness = new();
        harness.Auth.AuthenticatedUser = null;
        harness.Auth.RefreshedUser = User(id: 9);
        harness.Accounts.UserId = 42;

        await harness.Create().RefreshDashboardAsync();

        Assert.Equal([42L], harness.Auth.TokenRequests);
        DashboardSnapshotRequest request = Assert.Single(harness.Dashboard.Requests);
        Assert.Equal("42", request.UserId);
        Assert.Same(harness.Auth.RefreshedUser, request.User);
    }

    [Fact]
    public async Task Refresh_WithThePublicToken_UsesThePublicPartition()
    {
        DashboardPageHarness harness = new();
        harness.Auth.Token = static _ => GitHubAuthenticationConstants.PublicAccessToken;

        await harness.Create().RefreshDashboardAsync();

        Assert.Equal("public", harness.Dashboard.Requests.Single().UserId);
    }

    [Fact]
    public async Task Refresh_WithoutAnAccountId_UsesTheCurrentPartition()
    {
        DashboardPageHarness harness = new();
        harness.Auth.AuthenticatedUser = null;
        harness.Accounts.UserId = 0;

        await harness.Create().RefreshDashboardAsync();

        Assert.Equal("current", harness.Dashboard.Requests.Single().UserId);
    }

    [Theory]
    [InlineData(AuthSessionRecoveryState.Offline, "You are offline. Try again when connected; your saved GitHub session is kept.", 0)]
    [InlineData(AuthSessionRecoveryState.Expired, Unavailable, 1)]
    [InlineData(AuthSessionRecoveryState.None, Unavailable, 0)]
    [InlineData(AuthSessionRecoveryState.Cancelled, Unavailable, 0)]
    [InlineData(AuthSessionRecoveryState.ServiceUnavailable, Unavailable, 0)]
    public async Task Refresh_WithoutAToken_SaysWhyAndLoadsNothing(
        AuthSessionRecoveryState state,
        string expected,
        int signOuts)
    {
        DashboardPageHarness harness = new();
        harness.Auth.Token = static _ => null;
        harness.Auth.RecoveryState = state;
        DashboardPageViewModel viewModel = harness.Create();

        await viewModel.RefreshDashboardAsync();

        Assert.Equal(expected, viewModel.DashboardStatusText);
        Assert.Equal(signOuts, harness.Auth.SignOutCount);
        Assert.Empty(harness.Dashboard.Requests);
        Assert.Empty(harness.Events("dashboard.refresh.started"));
        Assert.Equal(["result=auth_error source=home"], harness.Events("dashboard.refresh.completed"));
        Assert.False(viewModel.IsDashboardRefreshing);
        Assert.False(viewModel.IsActivityLoading);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task Refresh_WithABlankToken_LoadsNothing(string token)
    {
        DashboardPageHarness harness = new();
        harness.Auth.Token = _ => token;

        await harness.Create().RefreshDashboardAsync();

        Assert.Empty(harness.Dashboard.Requests);
    }

    [Fact]
    public async Task Refresh_WhileLoading_MarksEverySectionLoading()
    {
        DashboardPageHarness harness = new();
        TaskCompletionSource<DashboardHomeSnapshot> pending = harness.Dashboard.Hold();
        DashboardPageViewModel viewModel = harness.Create();

        Task refresh = viewModel.RefreshDashboardAsync();

        Assert.True(viewModel.IsDashboardRefreshing);
        Assert.True(viewModel.IsActivityLoading && viewModel.IsRepositoryLoading && viewModel.IsRecommendationLoading && viewModel.IsNotificationLoading);
        Assert.Equal("Loading Home dashboard...", viewModel.DashboardStatusText);
        Assert.Equal(["result=started source=home"], harness.Events("dashboard.refresh.started"));
        pending.SetResult(Snapshot());
        await refresh;
        Assert.False(viewModel.IsDashboardRefreshing);
        Assert.False(viewModel.IsActivityLoading || viewModel.IsRepositoryLoading || viewModel.IsRecommendationLoading || viewModel.IsNotificationLoading);
    }

    [Fact]
    public async Task Refresh_WithCachedSections_MarksOnlyTheEmptyOnesLoading()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(
            repositories: Section(RepositoryList(2)),
            notifications: Section(NotificationList(1))));
        TaskCompletionSource<DashboardHomeSnapshot> pending = harness.Dashboard.Hold();

        Task refresh = viewModel.RefreshDashboardAsync();

        Assert.True(viewModel.IsActivityLoading);
        Assert.True(viewModel.IsRecommendationLoading);
        Assert.False(viewModel.IsRepositoryLoading);
        Assert.False(viewModel.IsNotificationLoading);
        Assert.Equal("Refreshing Home while keeping cached sections visible.", viewModel.DashboardStatusText);
        Assert.Equal(2, viewModel.RecentRepositories.Count);
        pending.SetResult(Snapshot(repositories: Section(RepositoryList(2))));
        await refresh;
    }

    [Theory]
    [InlineData("metrics")]
    [InlineData("activity")]
    [InlineData("repositories")]
    [InlineData("recommendations")]
    [InlineData("notifications")]
    public async Task Refresh_WithAnySectionCached_SaysItKeepsTheCachedSections(string cached)
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(
            metrics: cached == "metrics" ? Section(new[] { Metric("Stars", "1") }) : null,
            activity: cached == "activity" ? Section(ActivityList(1)) : null,
            repositories: cached == "repositories" ? Section(RepositoryList(1)) : null,
            recommendations: cached == "recommendations" ? Section(RepositoryList(1)) : null,
            notifications: cached == "notifications" ? Section(NotificationList(1)) : null));
        harness.Dashboard.Hold();

        _ = viewModel.RefreshDashboardAsync();

        Assert.Equal("Refreshing Home while keeping cached sections visible.", viewModel.DashboardStatusText);
    }

    [Fact]
    public async Task Refresh_WhileAnotherRefreshRuns_DoesNothing()
    {
        DashboardPageHarness harness = new();
        TaskCompletionSource<DashboardHomeSnapshot> pending = harness.Dashboard.Hold();
        DashboardPageViewModel viewModel = harness.Create();
        Task first = viewModel.RefreshDashboardAsync();

        Task second = viewModel.RefreshDashboardAsync();

        // Checked without awaiting, so a second refresh that waits on the held snapshot
        // fails here instead of hanging the run.
        Assert.True(second.IsCompletedSuccessfully);
        Assert.Single(harness.Dashboard.Requests);
        Assert.Single(harness.Auth.TokenRequests);
        Assert.Single(harness.Events("dashboard.refresh.started"));
        pending.SetResult(Snapshot());
        await first;
    }

    [Theory]
    [InlineData(CacheState.Fresh, CacheState.Fresh, CacheState.Fresh, CacheState.Fresh, CacheState.Fresh, CacheState.Fresh)]
    [InlineData(CacheState.Miss, CacheState.Fresh, CacheState.Fresh, CacheState.Fresh, CacheState.Fresh, CacheState.Miss)]
    [InlineData(CacheState.Fresh, CacheState.Fresh, CacheState.Fresh, CacheState.Fresh, CacheState.Stale, CacheState.Stale)]
    [InlineData(CacheState.Fresh, CacheState.Refreshing, CacheState.Miss, CacheState.Fresh, CacheState.Fresh, CacheState.Stale)]
    [InlineData(CacheState.Fresh, CacheState.Fresh, CacheState.Error, CacheState.Stale, CacheState.Fresh, CacheState.Error)]
    [InlineData(CacheState.Fresh, CacheState.Fresh, CacheState.Fresh, CacheState.Error, CacheState.Miss, CacheState.Error)]
    public async Task Refresh_TracksTheWorstCacheStateOfAllSections(
        CacheState metrics,
        CacheState repositories,
        CacheState activity,
        CacheState notifications,
        CacheState recommendations,
        CacheState expected)
    {
        DashboardPageHarness harness = new();
        harness.Dashboard.Returns(Snapshot(
            metrics: Section<DashboardMetricItem[]>([], metrics),
            repositories: Section<GitHubRepository[]>([], repositories),
            activity: Section<GitHubActivityEvent[]>([], activity),
            notifications: Section<GitHubNotificationThread[]>([], notifications),
            recommendations: Section<GitHubRepository[]>([], recommendations)));

        await harness.Create().RefreshDashboardAsync();

        Assert.Equal([$"cache_state={expected} result=success source=home"], harness.Events("dashboard.refresh.completed"));
    }

    [Theory]
    [InlineData("", "Home dashboard is current.")]
    [InlineData("metrics", "Showing cached Home data while refreshing.")]
    [InlineData("repositories", "Showing cached Home data while refreshing.")]
    [InlineData("activity", "Showing cached Home data while refreshing.")]
    [InlineData("notifications", "Showing cached Home data while refreshing.")]
    [InlineData("recommendations", "Showing cached Home data while refreshing.")]
    public async Task Refresh_SaysWhetherAnySectionIsStillRefreshing(string refreshing, string expected)
    {
        DashboardPageHarness harness = new();
        harness.Dashboard.Returns(Snapshot(
            metrics: Section<DashboardMetricItem[]>([], refreshing: refreshing == "metrics"),
            repositories: Section<GitHubRepository[]>([], refreshing: refreshing == "repositories"),
            activity: Section<GitHubActivityEvent[]>([], refreshing: refreshing == "activity"),
            notifications: Section<GitHubNotificationThread[]>([], refreshing: refreshing == "notifications"),
            recommendations: Section<GitHubRepository[]>([], refreshing: refreshing == "recommendations")));
        DashboardPageViewModel viewModel = harness.Create();

        await viewModel.RefreshDashboardAsync();

        Assert.Equal(expected, viewModel.DashboardStatusText);
    }

    [Fact]
    public async Task Refresh_WhenCancelled_TracksItAndRethrows()
    {
        DashboardPageHarness harness = new();
        harness.Dashboard.Snapshot = static _ => Task.FromException<DashboardHomeSnapshot>(new OperationCanceledException());
        DashboardPageViewModel viewModel = harness.Create();

        await Assert.ThrowsAsync<OperationCanceledException>(() => viewModel.RefreshDashboardAsync());

        Assert.Equal(["result=cancelled source=home"], harness.Events("dashboard.refresh.completed"));
        Assert.False(viewModel.IsDashboardRefreshing);
        Assert.False(viewModel.IsActivityLoading);
        Assert.Equal("Loading Home dashboard...", viewModel.DashboardStatusText);
    }

    [Fact]
    public async Task Refresh_WhenGitHubRejectsTheToken_ReportsItWithoutThrowing()
    {
        DashboardPageHarness harness = new();
        GitHubAuthenticationException error = new("expired");
        harness.Dashboard.Snapshot = _ => Task.FromException<DashboardHomeSnapshot>(error);
        DashboardPageViewModel viewModel = harness.Create();

        await viewModel.RefreshDashboardAsync();

        Assert.Equal("GitHub authentication is no longer valid. Please sign in again.", viewModel.DashboardStatusText);
        Assert.Equal([error], harness.Auth.AuthenticationFailures);
        Assert.Equal(["result=auth_error source=home"], harness.Events("dashboard.refresh.completed"));
        Assert.Equal(0, harness.Auth.SignOutCount);
        Assert.False(viewModel.IsDashboardRefreshing);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Refresh_WhenGitHubFailsWithNothingCached_ShowsTheError(bool network)
    {
        DashboardPageHarness harness = new();
        Exception error = network
            ? new HttpRequestException("offline")
            : new GitHubApiException(HttpStatusCode.InternalServerError, "server error");
        harness.Dashboard.Snapshot = _ => Task.FromException<DashboardHomeSnapshot>(error);
        DashboardPageViewModel viewModel = harness.Create();

        await viewModel.RefreshDashboardAsync();

        Assert.Equal(UserFacingError.For(error, UserFacingErrorKind.Refresh, "dashboard"), viewModel.DashboardStatusText);
        Assert.Equal(["result=error source=home"], harness.Events("dashboard.refresh.completed"));
        Assert.Empty(harness.Auth.AuthenticationFailures);
    }

    [Fact]
    public async Task Refresh_WhenGitHubFailsWithSectionsCached_KeepsThem()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot(repositories: Section(RepositoryList(2))));
        harness.Dashboard.Snapshot = static _ => Task.FromException<DashboardHomeSnapshot>(new HttpRequestException("offline"));

        await viewModel.RefreshDashboardAsync();

        Assert.Equal("Home refresh failed. Showing cached dashboard data.", viewModel.DashboardStatusText);
        Assert.Equal(2, viewModel.RecentRepositories.Count);
    }

    [Fact]
    public async Task Refresh_WhenSomethingElseFails_TracksItAndRethrows()
    {
        DashboardPageHarness harness = new();
        harness.Dashboard.Snapshot = static _ => Task.FromException<DashboardHomeSnapshot>(new InvalidOperationException("bug"));
        DashboardPageViewModel viewModel = harness.Create();

        await Assert.ThrowsAsync<InvalidOperationException>(() => viewModel.RefreshDashboardAsync());

        Assert.Equal(["result=error source=home"], harness.Events("dashboard.refresh.completed"));
        Assert.False(viewModel.IsDashboardRefreshing);
        Assert.False(viewModel.IsNotificationLoading);
    }

    [Fact]
    public async Task RefreshShortcuts_EachRefreshTheWholeDashboard()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = harness.Create();

        await viewModel.RefreshRecentRepositoriesAsync();
        await viewModel.RefreshActivityAsync();
        await viewModel.RefreshCommand.ExecuteAsync(null);

        Assert.Equal(3, harness.Dashboard.Requests.Count);
    }

    [Fact]
    public async Task StarLibraryChange_BeforeInitialize_DoesNothing()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = harness.Create();

        viewModel.NotifyStarLibraryChanged("42");
        await Task.Yield();

        Assert.Empty(harness.Dashboard.Requests);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("7")]
    [InlineData("public")]
    public async Task StarLibraryChange_ForAnotherAccount_DoesNothing(string userId)
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot());

        viewModel.NotifyStarLibraryChanged(userId);
        await Task.Yield();

        Assert.Empty(harness.Dashboard.Requests);
    }

    [Fact]
    public async Task StarLibraryChange_WithoutAToken_DoesNothing()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot());
        harness.Auth.Token = static _ => null;

        viewModel.NotifyStarLibraryChanged("42");
        await Task.Yield();

        Assert.Empty(harness.Auth.TokenRequests);
    }

    [Fact]
    public async Task StarLibraryChange_WhenIdle_RefreshesInTheBackground()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot());

        viewModel.NotifyStarLibraryChanged("42");

        await AsyncTestWait.UntilAsync(() => harness.Dashboard.Requests.Count == 1, "the star refresh");
        await AsyncTestWait.UntilAsync(() => !viewModel.IsDashboardRefreshing, "the star refresh to finish");
    }

    [Fact]
    public async Task StarLibraryChange_WithThePublicToken_MatchesThePublicPartition()
    {
        DashboardPageHarness harness = new();
        harness.Auth.Token = static _ => GitHubAuthenticationConstants.PublicAccessToken;
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot());

        viewModel.NotifyStarLibraryChanged("public");

        await AsyncTestWait.UntilAsync(() => harness.Dashboard.Requests.Count == 1, "the star refresh");
    }

    [Fact]
    public async Task StarLibraryChanges_DuringARefresh_RefreshOnceAfterIt()
    {
        DashboardPageHarness harness = new();
        DashboardPageViewModel viewModel = await harness.CreateLoadedAsync(Snapshot());
        TaskCompletionSource<DashboardHomeSnapshot> pending = harness.Dashboard.Hold();
        Task refresh = viewModel.RefreshDashboardAsync();

        viewModel.NotifyStarLibraryChanged("42");
        viewModel.NotifyStarLibraryChanged("42");

        Assert.Single(harness.Dashboard.Requests);
        pending.SetResult(Snapshot());
        await refresh;
        await AsyncTestWait.UntilAsync(() => harness.Dashboard.Requests.Count == 2, "the follow-up star refresh");
        await AsyncTestWait.UntilAsync(() => !viewModel.IsDashboardRefreshing, "the follow-up to finish");
        await Task.Delay(50);
        Assert.Equal(2, harness.Dashboard.Requests.Count);
    }
}
