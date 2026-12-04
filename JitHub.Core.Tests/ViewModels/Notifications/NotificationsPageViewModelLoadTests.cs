using System.Net;
using JitHub.Core.Models.GitHub.Notifications;
using JitHub.Core.Services.Authentication;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.GitHub.Transport;
using JitHub.Core.Services.Notifications;
using JitHub.Core.Services.Telemetry;
using JitHub.Core.Tests.TestSupport;
using JitHub.Core.Tests.TestSupport.Notifications;
using JitHub.Core.ViewModels.Notifications;
using Xunit;

namespace JitHub.Core.Tests.ViewModels.Notifications;

public sealed class NotificationsPageViewModelLoadTests
{
    public static TheoryData<Exception, string> LoadFailures => new()
    {
        { new GitHubAuthenticationException("expired"), "authentication" },
        { new GitHubApiException(HttpStatusCode.BadGateway, "bad gateway"), "api" },
        { new HttpRequestException("offline"), "network" },
        { new InvalidOperationException("bug"), "unexpected" }
    };

    [Fact]
    public async Task Initialize_AsksForTheFirstUnreadPageWithTheSignedInAccount()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();

        Assert.Equal(
            [new NotificationPageRequest("token", "42", NotificationListFilter.Unread, 1, 50, QueryFetchPolicy.StaleFirst)],
            harness.Service.PageRequests);
        Assert.Equal([42L], harness.Auth.TokenRequests);
        Assert.Equal(["source=shell"], harness.Events("notifications.opened"));
    }

    [Fact]
    public async Task Initialize_RunsOnlyOnce()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();
        await viewModel.InitializeAsync();

        Assert.Single(harness.Service.PageRequests);
        Assert.Single(harness.Events("notifications.opened"));
        Assert.Equal(1, harness.Tasks.ActiveTaskCount);
    }

    [Fact]
    public async Task Initialize_AfterDispose_LoadsAgain()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1");

        viewModel.Dispose();
        await viewModel.InitializeAsync();

        Assert.Single(harness.Service.PageRequests);
        Assert.Single(harness.Events("notifications.opened"));
    }

    [Fact]
    public async Task Initialize_WithoutAToken_AsksTheUserToSignIn()
    {
        using NotificationsPageHarness harness = new();
        harness.Auth.Token = static _ => null;
        NotificationsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();

        Assert.Empty(harness.Service.PageRequests);
        Assert.True(viewModel.IsErrorVisible);
        Assert.Equal("Sign in to view notifications.", viewModel.ErrorMessage);
        Assert.False(viewModel.IsLoading);
        Assert.True(viewModel.IsEmpty);
        Assert.Equal("0 notifications loaded (partial)", viewModel.ResultCountText);
        Assert.Empty(harness.Events("notifications.list.loaded"));
    }

    [Fact]
    public async Task PublicAccess_UsesThePublicPartition()
    {
        using NotificationsPageHarness harness = new();
        harness.Auth.Token = static _ => GitHubAuthenticationConstants.PublicAccessToken;
        NotificationsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();

        NotificationPageRequest request = Assert.Single(harness.Service.PageRequests);
        Assert.Equal(GitHubAuthenticationConstants.PublicAccessToken, request.AccessToken);
        Assert.Equal("public", request.UserId);
    }

    [Fact]
    public async Task WithoutASignedInUser_UsesTheSavedAccount()
    {
        using NotificationsPageHarness harness = new();
        harness.Auth.AuthenticatedUser = null;
        harness.Accounts.UserId = 7;
        NotificationsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();

        Assert.Equal("7", Assert.Single(harness.Service.PageRequests).UserId);
        Assert.Equal([7L], harness.Auth.TokenRequests);
    }

    [Fact]
    public async Task WithoutAnyAccount_UsesTheCurrentPartitionWithoutRefreshingTheToken()
    {
        using NotificationsPageHarness harness = new();
        harness.Auth.AuthenticatedUser = null;
        harness.Accounts.UserId = 0;
        harness.Service.Page = static (_, _) => Task.FromResult(NotificationTestData.Result(NotificationTestData.Thread("1")));
        NotificationsPageViewModel viewModel = harness.Create();

        // Current behavior: the page loads, then the task coordinator refuses to poll
        // for the "current" partition, so initialization fails after the rows are shown.
        await Assert.ThrowsAsync<ArgumentException>(viewModel.InitializeAsync);

        Assert.Equal("current", Assert.Single(harness.Service.PageRequests).UserId);
        Assert.Empty(harness.Auth.TokenRequests);
        Assert.Single(viewModel.Notifications);
        Assert.Equal(0, harness.Tasks.ActiveTaskCount);
    }

    [Fact]
    public async Task FirstLoad_ShowsLoadingUntilThePageArrives()
    {
        using NotificationsPageHarness harness = new();
        TaskCompletionSource<CachedResult<GitHubNotificationThread[]>> page =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Service.Page = (_, _) => page.Task;
        NotificationsPageViewModel viewModel = harness.Create();

        Task loading = viewModel.InitializeAsync();

        Assert.True(viewModel.IsLoading);
        Assert.False(viewModel.IsEmpty);
        page.SetResult(NotificationTestData.Result());
        await loading.WaitAsync(AsyncTestWait.HangGuard);
        Assert.False(viewModel.IsLoading);
        Assert.True(viewModel.IsEmpty);
        Assert.Equal("0 notifications", viewModel.ResultCountText);
    }

    [Fact]
    public async Task Reload_WithRowsShown_KeepsTheRowsInsteadOfTheLoadingState()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1");
        TaskCompletionSource<CachedResult<GitHubNotificationThread[]>> page =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Service.Page = (_, _) => page.Task;

        Task changing = viewModel.ChangeFilterAsync(NotificationListFilter.All);

        Assert.False(viewModel.IsLoading);
        Assert.Single(viewModel.Notifications);
        page.SetResult(NotificationTestData.Result(NotificationTestData.Thread("2")));
        await changing.WaitAsync(AsyncTestWait.HangGuard);
        Assert.Equal("2", Assert.Single(viewModel.Notifications).StableKey);
    }

    [Theory]
    [InlineData(1, "1 notification")]
    [InlineData(2, "2 notifications")]
    public async Task CompleteFirstPage_ReportsAuthoritativeLoadedScope(int count, string expected)
    {
        using NotificationsPageHarness harness = new();
        harness.Service.Page = (_, _) => Task.FromResult(NotificationTestData.Result(NotificationTestData.Threads(count)));
        NotificationsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();

        Assert.Equal(expected, viewModel.ResultCountText);
        Assert.False(viewModel.HasMore);
        Assert.False(viewModel.IsEmpty);
        Assert.False(viewModel.IsErrorVisible);
    }

    [Fact]
    public async Task FullFirstPage_OffersMoreAndReportsAPartialScope()
    {
        using NotificationsPageHarness harness = new();
        harness.Service.Page = (_, _) => Task.FromResult(NotificationTestData.Result(NotificationTestData.Threads(50)));
        NotificationsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();

        Assert.True(viewModel.HasMore);
        Assert.Equal("50 notifications loaded (partial)", viewModel.ResultCountText);
        Assert.Equal(50, harness.Inbox.UnreadCount);
        Assert.True(harness.Inbox.IsPartial);
    }

    [Fact]
    public async Task UnreadPage_PublishesTheAccountWideUnreadCount()
    {
        using NotificationsPageHarness harness = new();

        await harness.CreateLoadedAsync("1", "2", "3");

        Assert.Equal(3, harness.Inbox.UnreadCount);
        Assert.False(harness.Inbox.IsPartial);
        Assert.Equal("3", harness.Inbox.BadgeText);
    }

    [Fact]
    public async Task ParticipatingList_DoesNotReplaceAccountWideUnreadCount()
    {
        using NotificationsPageHarness harness = new();
        harness.Service.Page = static (request, _) => Task.FromResult(request.Filter == NotificationListFilter.Unread
            ? NotificationTestData.Result(NotificationTestData.Threads(3))
            : NotificationTestData.Result(NotificationTestData.Thread("participating")));
        NotificationsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();
        await viewModel.ChangeFilterAsync(NotificationListFilter.Participating);

        Assert.Equal("participating", Assert.Single(viewModel.Notifications).StableKey);
        Assert.Equal(3, harness.Inbox.UnreadCount);
        Assert.Equal("3", harness.Inbox.BadgeText);
    }

    [Fact]
    public async Task ReachableLoad_RecordsATimedSuccess()
    {
        using NotificationsPageHarness harness = new();
        harness.Service.Page = static (_, _) => Task.FromResult(NotificationTestData.Result(NotificationTestData.Thread("1")));
        NotificationsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();

        Assert.Equal(["source=shell"], harness.Events("notifications.opened"));
        Assert.Equal(
            [$"cache_state=Fresh count_bucket={TelemetryTaxonomy.CountBucket(1)} error_kind=null result=success"],
            harness.Events("notifications.list.loaded"));
        Assert.All(harness.DurationBuckets("notifications.list.loaded"), static bucket => Assert.False(string.IsNullOrWhiteSpace(bucket)));
    }

    [Fact]
    public async Task FirstPageFailure_SaysNotificationsCouldNotBeLoaded()
    {
        using NotificationsPageHarness harness = new();
        harness.Service.Page = static (_, _) =>
            Task.FromException<CachedResult<GitHubNotificationThread[]>>(new HttpRequestException("offline"));
        NotificationsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();

        Assert.True(viewModel.IsErrorVisible);
        Assert.Equal("Notifications could not be loaded.", viewModel.ErrorMessage);
        Assert.True(viewModel.IsEmpty);
        Assert.False(viewModel.HasMore);
        Assert.Equal("0 notifications loaded (partial)", viewModel.ResultCountText);
        Assert.Equal(["error_kind=network result=error"], harness.Events("notifications.list.loaded"));
        Assert.All(harness.DurationBuckets("notifications.list.loaded"), static bucket => Assert.False(string.IsNullOrWhiteSpace(bucket)));
    }

    [Theory]
    [MemberData(nameof(LoadFailures))]
    public async Task LoadFailure_RecordsWhatKindOfErrorItWas(Exception failure, string errorKind)
    {
        using NotificationsPageHarness harness = new();
        harness.Service.Page = (_, _) => Task.FromException<CachedResult<GitHubNotificationThread[]>>(failure);
        NotificationsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();

        Assert.Equal([$"error_kind={errorKind} result=error"], harness.Events("notifications.list.loaded"));
    }

    [Fact]
    public async Task LaterPageFailure_PreservesRowsAndReportsTruthfulPartialScope()
    {
        using NotificationsPageHarness harness = new();
        harness.Service.Page = static (request, _) => request.Page == 1
            ? Task.FromResult(NotificationTestData.Result(NotificationTestData.Threads(50)))
            : Task.FromException<CachedResult<GitHubNotificationThread[]>>(new HttpRequestException("page 2 unavailable"));
        NotificationsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();
        await viewModel.LoadMoreCommand.ExecuteAsync(null);

        Assert.Equal(50, viewModel.Notifications.Count);
        Assert.Equal("50 notifications loaded (partial)", viewModel.ResultCountText);
        Assert.True(viewModel.IsErrorVisible);
        Assert.Equal("Showing 50 notifications already loaded. More notifications could not be loaded.", viewModel.ErrorMessage);
        Assert.Equal(
            [
                $"cache_state=Fresh count_bucket={TelemetryTaxonomy.CountBucket(50)} error_kind=null result=success",
                "error_kind=network result=error"
            ],
            harness.Events("notifications.list.loaded"));
    }

    [Fact]
    public async Task CachedRefreshFailure_IsReportedAsCachedErrorInsteadOfSuccess()
    {
        using NotificationsPageHarness harness = new();
        harness.Service.Page = static (_, _) => Task.FromResult(NotificationTestData.Stale(
            new HttpRequestException("offline"),
            NotificationTestData.Thread("cached")));
        NotificationsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();

        Assert.Single(viewModel.Notifications);
        Assert.Equal("1 notification loaded (partial)", viewModel.ResultCountText);
        Assert.Equal("Showing 1 notification already loaded. Sync is incomplete.", viewModel.ErrorMessage);
        Assert.Equal(
            [$"cache_state=Stale count_bucket={TelemetryTaxonomy.CountBucket(1)} error_kind=network result=cached_error"],
            harness.Events("notifications.list.loaded"));
    }

    [Fact]
    public async Task CachedRefreshFailure_AddsToTheRowsAlreadyShown()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1", "2");
        harness.Service.Page = static (_, _) => Task.FromResult(NotificationTestData.Stale(
            new HttpRequestException("offline"),
            NotificationTestData.Thread("3")));

        await viewModel.ChangeFilterAsync(NotificationListFilter.All);

        Assert.Equal(["1", "2", "3"], viewModel.Notifications.Select(static item => item.StableKey));
    }

    [Fact]
    public async Task ThrowingTelemetry_DoesNotChangeNotificationLoadOutcome()
    {
        using NotificationsPageHarness harness = new();
        harness.Service.Page = static (_, _) => Task.FromResult(NotificationTestData.Result(NotificationTestData.Thread("1")));
        NotificationsPageViewModel viewModel = harness.Create(new ThrowingTelemetryService());

        await viewModel.InitializeAsync();
        await viewModel.ChangeFilterAsync(NotificationListFilter.All);

        Assert.Single(viewModel.Notifications);
        Assert.False(viewModel.IsErrorVisible);
    }

    [Fact]
    public async Task LoadMore_AsksForTheNextPageAndMergesItsRows()
    {
        using NotificationsPageHarness harness = new();
        harness.Service.Page = static (request, _) => Task.FromResult(request.Page == 1
            ? NotificationTestData.Result(NotificationTestData.Threads(50))
            : NotificationTestData.Result(
                NotificationTestData.Thread("2", title: "Renamed"),
                NotificationTestData.Thread("51")));
        NotificationsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();
        harness.ClearRecords();

        await viewModel.LoadMoreCommand.ExecuteAsync(null);

        Assert.Equal(
            [new NotificationPageRequest("token", "42", NotificationListFilter.Unread, 2, 50, QueryFetchPolicy.StaleFirst)],
            harness.Service.PageRequests);
        Assert.Equal(51, viewModel.Notifications.Count);
        Assert.Equal("Renamed", viewModel.Notifications[1].Title);
        Assert.Equal("51", viewModel.Notifications[50].StableKey);
        Assert.False(viewModel.HasMore);
        Assert.Equal("51 notifications", viewModel.ResultCountText);
    }

    [Fact]
    public async Task LoadMore_ShowsLoadingMoreAndIgnoresRepeatsUntilThePageArrives()
    {
        using NotificationsPageHarness harness = new();
        TaskCompletionSource<CachedResult<GitHubNotificationThread[]>> secondPage =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Service.Page = (request, _) => request.Page == 1
            ? Task.FromResult(NotificationTestData.Result(NotificationTestData.Threads(50)))
            : secondPage.Task;
        NotificationsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();

        Task loadingMore = viewModel.LoadMoreCommand.ExecuteAsync(null);
        await viewModel.LoadMoreCommand.ExecuteAsync(null);

        Assert.True(viewModel.IsLoadingMore);
        Assert.Equal(2, harness.Service.PageRequests.Count);
        secondPage.SetResult(NotificationTestData.Result());
        await loadingMore.WaitAsync(AsyncTestWait.HangGuard);
        Assert.False(viewModel.IsLoadingMore);
    }

    [Fact]
    public async Task LoadMore_WithoutMorePages_AsksForNothing()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1");

        await viewModel.LoadMoreCommand.ExecuteAsync(null);

        Assert.Empty(harness.Service.PageRequests);
        Assert.False(viewModel.IsLoadingMore);
    }

    [Fact]
    public async Task LoadMore_ForAFilterSetDirectlyMeanwhile_IsDiscarded()
    {
        using NotificationsPageHarness harness = new();
        TaskCompletionSource<CachedResult<GitHubNotificationThread[]>> secondPage =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Service.Page = (request, _) => request.Page == 1
            ? Task.FromResult(NotificationTestData.Result(NotificationTestData.Threads(50)))
            : secondPage.Task;
        NotificationsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();

        Task loadingMore = viewModel.LoadMoreCommand.ExecuteAsync(null);
        viewModel.SelectedFilter = NotificationListFilter.All;
        secondPage.SetResult(NotificationTestData.Result(NotificationTestData.Thread("51")));
        await loadingMore.WaitAsync(AsyncTestWait.HangGuard);

        Assert.Equal(50, viewModel.Notifications.Count);
        Assert.True(viewModel.HasMore);
    }

    [Fact]
    public async Task Search_FiltersLoadedRowsAndStatesTheShownScope()
    {
        using NotificationsPageHarness harness = new();
        harness.Service.Page = static (_, _) => Task.FromResult(NotificationTestData.Result(
            NotificationTestData.Thread("1", title: "Fix crash"),
            NotificationTestData.Thread("2", type: "PullRequest", title: "Docs"),
            NotificationTestData.Thread("3", reason: "mention", repository: "octo/tools")));
        NotificationsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();

        Assert.Equal(["1"], Search(viewModel, "  CRASH "));
        Assert.Equal("1 shown | 3 notifications", viewModel.ResultCountText);
        Assert.Equal(["2"], Search(viewModel, "pullrequest"));
        Assert.Equal(["3"], Search(viewModel, "MENTION"));
        Assert.Equal(["3"], Search(viewModel, "octo/"));
        Assert.Empty(Search(viewModel, "missing"));
        Assert.True(viewModel.IsEmpty);
        Assert.Equal("0 shown | 3 notifications", viewModel.ResultCountText);
        Assert.Equal(["1", "2", "3"], Search(viewModel, string.Empty));
        Assert.Equal("3 notifications", viewModel.ResultCountText);
    }

    [Theory]
    [InlineData(NotificationListFilter.All, "all")]
    [InlineData(NotificationListFilter.Participating, "participating")]
    public async Task ChangeFilter_AsksForTheNewListAndRecordsTheChange(NotificationListFilter filter, string filterType)
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1");

        await viewModel.ChangeFilterAsync(filter);

        Assert.Equal(filter, viewModel.SelectedFilter);
        Assert.Equal(
            [new NotificationPageRequest("token", "42", filter, 1, 50, QueryFetchPolicy.StaleFirst)],
            harness.Service.PageRequests);
        Assert.Equal([$"filter_type={filterType}"], harness.Events("notifications.filter.changed"));
    }

    [Fact]
    public async Task ChangeFilter_BackToUnread_RecordsTheUnreadFilter()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1");
        await viewModel.ChangeFilterAsync(NotificationListFilter.All);

        await viewModel.ChangeFilterAsync(NotificationListFilter.Unread);

        Assert.Equal(["filter_type=all", "filter_type=unread"], harness.Events("notifications.filter.changed"));
    }

    [Fact]
    public async Task ChangeFilter_ToTheShownList_DoesNothing()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1");

        await viewModel.ChangeFilterAsync(NotificationListFilter.Unread);

        Assert.Empty(harness.Service.PageRequests);
        Assert.Empty(harness.Events("notifications.filter.changed"));
    }

    [Fact]
    public async Task ChangeFilter_BeforeAnyPageLoaded_LoadsEvenTheSameList()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = harness.Create();

        await viewModel.ChangeFilterAsync(NotificationListFilter.Unread);

        Assert.Single(harness.Service.PageRequests);
        Assert.Equal(["filter_type=unread"], harness.Events("notifications.filter.changed"));
    }

    [Fact]
    public async Task ChangeFilter_HidesAnEarlierError()
    {
        using NotificationsPageHarness harness = new();
        harness.Service.Page = static (request, _) => request.Filter == NotificationListFilter.Unread
            ? Task.FromException<CachedResult<GitHubNotificationThread[]>>(new HttpRequestException("offline"))
            : Task.FromResult(NotificationTestData.Result(NotificationTestData.Thread("1")));
        NotificationsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();
        Assert.True(viewModel.IsErrorVisible);

        await viewModel.ChangeFilterAsync(NotificationListFilter.All);

        Assert.False(viewModel.IsErrorVisible);
        Assert.Single(viewModel.Notifications);
    }

    [Fact]
    public async Task ChangeFilter_IgnoresTheAnswerForAnEarlierFilter()
    {
        using NotificationsPageHarness harness = new();
        NotificationsPageViewModel viewModel = await harness.CreateLoadedAsync("1");
        TaskCompletionSource<CachedResult<GitHubNotificationThread[]>> allPage =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Service.Page = (request, _) => request.Filter == NotificationListFilter.All
            ? allPage.Task
            : Task.FromResult(NotificationTestData.Result(NotificationTestData.Thread("participating")));

        Task changingToAll = viewModel.ChangeFilterAsync(NotificationListFilter.All);
        await viewModel.ChangeFilterAsync(NotificationListFilter.Participating);
        allPage.SetResult(NotificationTestData.Result(NotificationTestData.Thread("all")));
        await changingToAll.WaitAsync(AsyncTestWait.HangGuard);

        Assert.Equal(NotificationListFilter.Participating, viewModel.SelectedFilter);
        Assert.Equal("participating", Assert.Single(viewModel.Notifications).StableKey);
    }

    [Fact]
    public async Task Dispose_DuringTheFirstLoad_CancelsItAndRecordsTheCancellation()
    {
        using NotificationsPageHarness harness = new();
        TaskCompletionSource requested = new(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Service.Page = (_, cancellationToken) =>
        {
            requested.TrySetResult();
            return NotificationTestData.Pending(cancellationToken);
        };
        NotificationsPageViewModel viewModel = harness.Create();
        Task loading = viewModel.InitializeAsync();
        await requested.Task.WaitAsync(AsyncTestWait.HangGuard);

        viewModel.Dispose();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => loading.WaitAsync(AsyncTestWait.HangGuard));
        Assert.False(viewModel.IsLoading);
        Assert.Equal(["result=cancelled"], harness.Events("notifications.list.loaded"));
        Assert.All(harness.DurationBuckets("notifications.list.loaded"), static bucket => Assert.False(string.IsNullOrWhiteSpace(bucket)));
        Assert.Equal(0, harness.Tasks.ActiveTaskCount);
    }

    [Fact]
    public async Task FilterChangeDuringReadMutation_RetriesAfterMutationSettles()
    {
        using NotificationsPageHarness harness = new();
        TaskCompletionSource mutation = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource firstParticipatingRequest = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int participatingRequests = 0;
        harness.Service.Page = (request, _) =>
        {
            if (request.Filter == NotificationListFilter.Unread)
            {
                return Task.FromResult(NotificationTestData.Result(NotificationTestData.Threads(2)));
            }

            int attempt = Interlocked.Increment(ref participatingRequests);
            firstParticipatingRequest.TrySetResult();
            return Task.FromResult(NotificationTestData.Result(
                NotificationTestData.Thread(attempt == 1 ? "stale-participating" : "current-participating")));
        };
        harness.Service.MarkRead = _ => mutation.Task;
        NotificationsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();

        NotificationViewItem item = viewModel.Notifications.Single(static entry => entry.StableKey == "1");
        Task markingRead = viewModel.MarkReadCommand.ExecuteAsync(item);
        Task changingFilter = viewModel.ChangeFilterAsync(NotificationListFilter.Participating);
        await firstParticipatingRequest.Task.WaitAsync(AsyncTestWait.HangGuard);

        Assert.False(changingFilter.IsCompleted);
        Assert.DoesNotContain(viewModel.Notifications, static entry => entry.StableKey == "stale-participating");

        mutation.SetResult();
        await Task.WhenAll(markingRead, changingFilter).WaitAsync(AsyncTestWait.HangGuard);

        Assert.Equal(2, participatingRequests);
        Assert.Equal(NotificationListFilter.Participating, viewModel.SelectedFilter);
        Assert.Equal("current-participating", Assert.Single(viewModel.Notifications).StableKey);
        Assert.False(harness.Inbox.HasActiveMutations);
    }

    [Fact]
    public async Task FilterChangeDuringFailedMuteMutation_RetriesAfterRollback()
    {
        using NotificationsPageHarness harness = new();
        TaskCompletionSource<GitHubNotificationSubscription> mutation =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource firstParticipatingRequest = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int participatingRequests = 0;
        harness.Service.Page = (request, _) =>
        {
            if (request.Filter == NotificationListFilter.Unread)
            {
                return Task.FromResult(NotificationTestData.Result(NotificationTestData.Thread("1")));
            }

            int attempt = Interlocked.Increment(ref participatingRequests);
            firstParticipatingRequest.TrySetResult();
            return Task.FromResult(NotificationTestData.Result(
                NotificationTestData.Thread(attempt == 1 ? "stale-participating" : "current-participating")));
        };
        harness.Service.Mute = _ => mutation.Task;
        NotificationsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();
        NotificationViewItem item = viewModel.Notifications[0];
        await viewModel.EnsureSubscriptionStateAsync(item);

        Task muting = viewModel.ToggleMuteCommand.ExecuteAsync(item);
        Task changingFilter = viewModel.ChangeFilterAsync(NotificationListFilter.Participating);
        await firstParticipatingRequest.Task.WaitAsync(AsyncTestWait.HangGuard);

        Assert.False(changingFilter.IsCompleted);
        mutation.SetException(new InvalidOperationException("offline"));
        await Task.WhenAll(muting, changingFilter).WaitAsync(AsyncTestWait.HangGuard);

        Assert.Equal(2, participatingRequests);
        Assert.Equal(NotificationListFilter.Participating, viewModel.SelectedFilter);
        Assert.Equal("current-participating", Assert.Single(viewModel.Notifications).StableKey);
        Assert.True(viewModel.IsErrorVisible);
        Assert.False(harness.Inbox.HasActiveMutations);
    }

    private static string[] Search(NotificationsPageViewModel viewModel, string text)
    {
        viewModel.SearchText = text;
        return viewModel.Notifications.Select(static item => item.StableKey).ToArray();
    }
}
