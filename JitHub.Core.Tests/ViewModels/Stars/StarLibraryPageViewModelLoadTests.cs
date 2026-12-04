using System.Diagnostics;
using JitHub.Core.Services.Authentication;
using JitHub.Core.Services.Stars;
using JitHub.Core.Tests.TestSupport;
using JitHub.Core.ViewModels.Stars;
using Xunit;

namespace JitHub.Core.Tests.ViewModels.Stars;

/// <summary>
/// Checks how the Stars page loads: the first page, the background load and sync after
/// it, and what closing the page stops.
/// </summary>
public sealed class StarLibraryPageViewModelLoadTests
{
    private const string FirstQuery = "42 All category=- search='' no-filter sort=RecentlyStarred 0+24";
    private const string FullQuery = "42 All category=- search='' no-filter sort=RecentlyStarred 0+100";

    [Fact]
    public async Task Initialize_WithoutATokenSaysSignInIsUnavailableAndCanTryAgain()
    {
        using StarLibraryPageHarness harness = new();
        harness.Auth.Token = static _ => " ";
        StarLibraryPageViewModel page = harness.Create();

        await page.InitializeAsync();

        Assert.Equal("GitHub authentication is unavailable.", page.StatusText);
        Assert.Equal(["cache_state=miss result=auth_error source=shell"], harness.Events("stars.opened"));
        Assert.Empty(harness.Library.Calls);
        Assert.Empty(harness.Tasks.Scheduled);
        Assert.False(page.IsLoading);

        harness.Auth.Token = static _ => "token";
        harness.Library.CachedPage = static (_, _) => Task.FromResult(StarLibraryData.Page(StarLibraryData.Items(1)));
        await page.InitializeAsync();

        Assert.Equal([$"LoadCachedPage token=token user=42 query={FirstQuery}"], harness.Library.Calls);
        Assert.Equal(["1"], page.Repositories.Select(static row => row.Key));
    }

    [Fact]
    public async Task Initialize_ShowsTheCachedStarsAndLoadsTheRestInTheBackground()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = harness.Create();
        bool loadingWhileReading = false;
        harness.Library.CachedPage = (_, _) =>
        {
            loadingWhileReading = page.IsLoading;
            return Task.FromResult(StarLibraryData.Page(StarLibraryData.Items(1, 2, 3)));
        };

        await page.InitializeAsync();

        Assert.True(loadingWhileReading);
        Assert.False(page.IsLoading);
        Assert.False(page.IsSyncing);
        Assert.Equal([42L], harness.Auth.TokenRequests);
        Assert.Equal([$"LoadCachedPage token=token user=42 query={FirstQuery}"], harness.Library.Calls);
        Assert.Equal(["1", "2", "3"], page.Repositories.Select(static row => row.Key));
        Assert.Equal("3 stars", page.ResultCountText);
        Assert.False(page.IsEmpty);
        Assert.False(page.HasMore);
        Assert.Equal(string.Empty, page.StatusText);
        Assert.Equal("No starred repositories", page.EmptyTitle);
        Assert.Equal("Repositories you star on GitHub will appear here automatically.", page.EmptyMessage);
        Assert.Equal(
            [
                "smart:all All stars 3",
                "smart:uncategorized Uncategorized 0",
                "smart:recently-starred Recently starred 3",
                "smart:recently-active Recently active 0",
                "smart:archived Archived 0"
            ],
            page.NavigationItems.Select(static item => $"{item.Id} {item.Title} {item.Count}"));
        Assert.Equal("smart:all", page.SelectedNavigationItem?.Id);
        Assert.Equal("smart:all", harness.Session.SelectedNavigationId);
        Assert.Equal(1, harness.Library.ChangedSubscriberCount);
        Assert.Equal(["stars.page_hydrate_and_synchronize 42"], harness.Tasks.Scheduled);
        Assert.Equal(["cache_state=local result=success source=shell"], harness.Events("stars.opened"));
    }

    [Fact]
    public async Task Initialize_WithNoCachedStarsSynchronizesBeforeShowingThem()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = harness.Create();
        bool syncingWhileSynchronizing = false;
        harness.Library.Synchronize = _ =>
        {
            syncingWhileSynchronizing = page.IsSyncing;
            return Task.FromResult(StarLibraryData.Sync());
        };
        harness.Library.Query = static (_, _) => Task.FromResult(
            StarLibraryData.Page(StarLibraryData.Items(5, 6), total: 30, hasMore: true, sync: StarLibraryData.Sync(complete: false)));

        await page.InitializeAsync();

        Assert.True(syncingWhileSynchronizing);
        Assert.False(page.IsSyncing);
        Assert.Equal(
            [
                $"LoadCachedPage token=token user=42 query={FirstQuery}",
                "Synchronize token=token user=42 full=False",
                $"Query {FirstQuery}"
            ],
            harness.Library.Calls);
        Assert.Equal(["5", "6"], page.Repositories.Select(static row => row.Key));
        Assert.Equal("30 indexed", page.ResultCountText);
        Assert.True(page.HasMore);
        Assert.Equal(["cache_state=miss result=success source=shell"], harness.Events("stars.opened"));
        Assert.Equal(["stars.page_hydrate_and_synchronize 42"], harness.Tasks.Scheduled);
    }

    [Fact]
    public async Task Initialize_ReadsTheCacheOnTheCallingThreadAndSynchronizesOffIt()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = harness.Create();
        SynchronizationContext pageThread = new();
        SynchronizationContext? cacheContext = null;
        SynchronizationContext? syncContext = pageThread;
        SynchronizationContext? queryContext = pageThread;
        harness.Library.CachedPage = (_, _) =>
        {
            cacheContext = SynchronizationContext.Current;
            return Task.FromResult(StarLibraryData.Page(StarLibraryData.Items()));
        };
        harness.Library.Synchronize = _ =>
        {
            syncContext = SynchronizationContext.Current;
            return Task.FromResult(StarLibraryData.Sync());
        };
        harness.Library.Query = (_, _) =>
        {
            queryContext = SynchronizationContext.Current;
            return Task.FromResult(StarLibraryData.Page(StarLibraryData.Items(1)));
        };

        await StartOn(pageThread, () => page.InitializeAsync());

        Assert.Same(pageThread, cacheContext);
        Assert.Null(syncContext);
        Assert.Null(queryContext);
        Assert.Equal(["1"], page.Repositories.Select(static row => row.Key));
    }

    [Fact]
    public async Task Initialize_RunsOnce()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync(1);

        await page.InitializeAsync();

        Assert.Empty(harness.Library.Calls);
        Assert.Empty(harness.Tasks.Scheduled);
        Assert.Equal(1, harness.Library.ChangedSubscriberCount);
    }

    [Fact]
    public async Task Initialize_CancelledReportsItAndCanStartAgain()
    {
        using StarLibraryPageHarness harness = new();
        harness.Library.CachedPage = static (_, _) => Task.FromException<StarLibraryPage>(new OperationCanceledException());
        StarLibraryPageViewModel page = harness.Create();

        await page.InitializeAsync();

        Assert.Equal(["cache_state=miss result=cancelled source=shell"], harness.Events("stars.opened"));
        Assert.Equal(0, harness.Library.ChangedSubscriberCount);
        Assert.Equal(string.Empty, page.StatusText);
        Assert.Empty(harness.Tasks.Scheduled);

        harness.Library.CachedPage = static (_, _) => Task.FromResult(StarLibraryData.Page(StarLibraryData.Items(1)));
        await page.InitializeAsync();

        Assert.Equal(2, harness.Library.Calls.Count);
        Assert.Equal(["1"], page.Repositories.Select(static row => row.Key));
    }

    [Fact]
    public async Task Initialize_CancelledDuringSyncStopsShowingSync()
    {
        using StarLibraryPageHarness harness = new();
        harness.Library.Synchronize = static _ => Task.FromException<StarSyncState>(new OperationCanceledException());
        StarLibraryPageViewModel page = harness.Create();

        await page.InitializeAsync();

        Assert.False(page.IsSyncing);
        Assert.False(page.IsLoading);
        Assert.Equal(["cache_state=miss result=cancelled source=shell"], harness.Events("stars.opened"));
    }

    [Fact]
    public async Task Initialize_FailureSaysStarsCouldNotBeLoadedAndDoesNotRetry()
    {
        using StarLibraryPageHarness harness = new();
        harness.Library.CachedPage = static (_, _) => Task.FromException<StarLibraryPage>(new InvalidOperationException("broken"));
        StarLibraryPageViewModel page = harness.Create();

        await page.InitializeAsync();
        await page.InitializeAsync();

        Assert.Equal("Stars could not be loaded.", page.StatusText);
        Assert.Equal(["cache_state=miss result=error source=shell"], harness.Events("stars.opened"));
        Assert.Single(harness.Library.Calls);
        Assert.Equal(0, harness.Library.ChangedSubscriberCount);
        Assert.False(page.IsLoading);
    }

    [Fact]
    public async Task Initialize_SyncFailureKeepsShowingSync()
    {
        using StarLibraryPageHarness harness = new();
        harness.Library.Synchronize = static _ => Task.FromException<StarSyncState>(new InvalidOperationException("offline"));
        StarLibraryPageViewModel page = harness.Create();

        await page.InitializeAsync();

        Assert.True(page.IsSyncing);
        Assert.False(page.IsLoading);
        Assert.Equal("Stars could not be loaded.", page.StatusText);
    }

    [Fact]
    public async Task Initialize_FailureAfterShowingRowsSaysTheLocalLibraryIsShown()
    {
        using StarLibraryPageHarness harness = new();
        harness.Library.CachedPage = static (_, _) => Task.FromResult(StarLibraryData.Page(StarLibraryData.Items(1)));
        harness.Tasks.ScheduleFailure = new ObjectDisposedException("tasks");
        StarLibraryPageViewModel page = harness.Create();

        await page.InitializeAsync();

        Assert.Equal("Stars could not be synchronized. Showing the local library.", page.StatusText);
        Assert.Equal(
            ["cache_state=local result=success source=shell", "cache_state=local result=error source=shell"],
            harness.Events("stars.opened"));
        Assert.Equal(1, harness.Library.ChangedSubscriberCount);
    }

    [Fact]
    public async Task Initialize_WithThePublicTokenUsesThePublicLibrary()
    {
        using StarLibraryPageHarness harness = new();
        harness.Auth.Token = static _ => GitHubAuthenticationConstants.PublicAccessToken;
        StarLibraryPageViewModel page = harness.Create();

        await page.InitializeAsync();

        Assert.Equal(
            [$"LoadCachedPage token=__JITHUB_PUBLIC__ user=public query=public All category=- search='' no-filter sort=RecentlyStarred 0+24"],
            harness.Library.Calls.Take(1));
        Assert.Equal(["stars.page_hydrate_and_synchronize public"], harness.Tasks.Scheduled);
    }

    [Fact]
    public async Task Initialize_PrefersTheSignedInUserOverTheSavedAccount()
    {
        using StarLibraryPageHarness harness = new();
        harness.Auth.AuthenticatedUser = new() { Id = 7, Login = "seven" };
        StarLibraryPageViewModel page = harness.Create();

        await page.InitializeAsync();

        Assert.Equal([7L], harness.Auth.TokenRequests);
        Assert.StartsWith("LoadCachedPage token=token user=7 query=7 ", harness.Library.Calls[0], StringComparison.Ordinal);
        Assert.Equal(["stars.page_hydrate_and_synchronize 7"], harness.Tasks.Scheduled);
    }

    [Fact]
    public async Task Initialize_WithoutAnAccountLoadsTheCurrentLibraryButSchedulesNoLaterWork()
    {
        using StarLibraryPageHarness harness = new();
        harness.Auth.AuthenticatedUser = null;
        harness.Accounts.UserId = 0;
        harness.Library.CachedPage = static (_, _) => Task.FromResult(StarLibraryData.Page(StarLibraryData.Items(1)));
        StarLibraryPageViewModel page = harness.Create();

        await page.InitializeAsync();
        page.SelectedLanguage = "Go";
        harness.Library.RaiseChanged("current", StarLibraryChangeKind.Items);
        harness.UiThread.RunPending();

        Assert.Equal([0L], harness.Auth.TokenRequests);
        Assert.StartsWith("LoadCachedPage token=token user=current query=current ", harness.Library.Calls[0], StringComparison.Ordinal);
        Assert.Equal(["stars.page_hydrate_and_synchronize current"], harness.Tasks.Scheduled);
    }

    [Fact]
    public async Task BackgroundLoad_WaitsThenLoadsNavigationAndSynchronizesCachedStars()
    {
        using StarLibraryPageHarness harness = new();
        harness.Library.CachedPage = static (_, _) => Task.FromResult(StarLibraryData.Page(StarLibraryData.Items(1)));
        harness.Library.Query = static (_, _) => Task.FromResult(StarLibraryData.Page(StarLibraryData.Items(1)));
        StarLibraryPageViewModel page = harness.Create();
        bool syncingWhileSynchronizing = false;
        harness.Library.Synchronize = _ =>
        {
            syncingWhileSynchronizing = page.IsSyncing;
            return Task.FromResult(StarLibraryData.Sync());
        };
        await page.InitializeAsync();
        harness.ClearRecords();
        page.StatusText = "old";

        Stopwatch elapsed = Stopwatch.StartNew();
        await harness.Tasks.RunAllAsync();

        Assert.True(elapsed.Elapsed >= TimeSpan.FromMilliseconds(450), $"Waited only {elapsed.Elapsed}.");
        Assert.Equal(["stars.page_hydrate_and_synchronize completed"], harness.Tasks.Outcomes);
        Assert.Equal(
            [
                $"Initialize token=token user=42 query={FullQuery}",
                "Synchronize token=token user=42 full=False",
                $"Initialize token=token user=42 query={FullQuery}",
                $"Query {FullQuery}"
            ],
            harness.Library.Calls);
        Assert.Equal([42L, 42L, 42L], harness.Auth.TokenRequests);
        Assert.True(syncingWhileSynchronizing);
        Assert.False(page.IsSyncing);
        Assert.Equal(string.Empty, page.StatusText);
    }

    [Fact]
    public async Task BackgroundLoad_AfterAForegroundSyncOnlyLoadsNavigation()
    {
        using StarLibraryPageHarness harness = new();
        harness.Library.Query = static (_, _) => Task.FromResult(StarLibraryData.Page(StarLibraryData.Items(1)));
        StarLibraryPageViewModel page = harness.Create();
        await page.InitializeAsync();
        harness.ClearRecords();
        page.IsSyncing = true;

        await harness.Tasks.RunAllAsync();

        Assert.Equal([$"Initialize token=token user=42 query={FullQuery}"], harness.Library.Calls);
        Assert.False(page.IsSyncing);
    }

    [Theory]
    [InlineData(true, "Could not update Stars. Showing the local library.")]
    [InlineData(false, "Could not load Stars from GitHub.")]
    public async Task BackgroundSync_FailureSaysWhatIsShown(bool hasRows, string status)
    {
        using StarLibraryPageHarness harness = new();
        harness.Library.CachedPage = static (_, _) => Task.FromResult(StarLibraryData.Page(StarLibraryData.Items(1)));
        harness.Library.Query = static (_, _) => Task.FromResult(StarLibraryData.Page(StarLibraryData.Items(1)));
        harness.Library.Synchronize = static _ => Task.FromResult(StarLibraryData.Sync(error: "offline"));
        StarLibraryPageViewModel page = harness.Create();
        await page.InitializeAsync();
        if (!hasRows)
        {
            harness.Library.Query = static (_, _) => Task.FromResult(StarLibraryData.Page());
            await page.UnstarAsync(page.Repositories[0]);
            harness.Library.Query = static (_, _) => Task.FromResult(StarLibraryData.Page(StarLibraryData.Items(1)));
        }

        await harness.Tasks.RunAllAsync();

        Assert.Equal(status, page.StatusText);
        Assert.False(page.IsSyncing);
    }

    [Fact]
    public async Task BackgroundSync_FailureStopsShowingSync()
    {
        using StarLibraryPageHarness harness = new();
        harness.Library.CachedPage = static (_, _) => Task.FromResult(StarLibraryData.Page(StarLibraryData.Items(1)));
        harness.Library.Synchronize = static _ => Task.FromException<StarSyncState>(new InvalidOperationException("offline"));
        StarLibraryPageViewModel page = harness.Create();
        await page.InitializeAsync();

        await harness.Tasks.RunAllAsync();

        Assert.Equal(["stars.page_hydrate_and_synchronize failed: InvalidOperationException"], harness.Tasks.Outcomes);
        Assert.False(page.IsSyncing);
    }

    [Fact]
    public async Task BackgroundLoad_WithoutATokenFails()
    {
        using StarLibraryPageHarness harness = new();
        harness.Library.CachedPage = static (_, _) => Task.FromResult(StarLibraryData.Page(StarLibraryData.Items(1)));
        StarLibraryPageViewModel page = harness.Create();
        await page.InitializeAsync();
        harness.ClearRecords();
        harness.Auth.Token = static _ => null;

        await harness.Tasks.RunAllAsync();

        Assert.Equal(["stars.page_hydrate_and_synchronize failed: GitHubAuthenticationException"], harness.Tasks.Outcomes);
        Assert.Empty(harness.Library.Calls);
    }

    [Fact]
    public async Task Dispose_StopsLiveUpdatesAndBackgroundWork()
    {
        using StarLibraryPageHarness harness = new();
        harness.Library.CachedPage = static (_, _) => Task.FromResult(StarLibraryData.Page(StarLibraryData.Items(1)));
        StarLibraryPageViewModel page = harness.Create();
        await page.InitializeAsync();
        CancellationToken backgroundToken = harness.Tasks.Tokens[0];
        harness.ClearRecords();

        page.Dispose();
        page.Dispose();
        page.SelectedLanguage = "Go";
        await harness.Tasks.RunAllAsync();

        Assert.True(backgroundToken.IsCancellationRequested);
        Assert.Equal(0, harness.Library.ChangedSubscriberCount);
        Assert.Equal(["stars.page_hydrate_and_synchronize cancelled"], harness.Tasks.Outcomes);
        Assert.Empty(harness.Tasks.Scheduled);
        Assert.Empty(harness.Library.Calls);
    }

    // Starts the call with the given context as the caller's, as the UI thread would be,
    // and puts the test's own context back before awaiting it.
    private static Task StartOn(SynchronizationContext context, Func<Task> start)
    {
        SynchronizationContext? original = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            return start();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(original);
        }
    }
}
