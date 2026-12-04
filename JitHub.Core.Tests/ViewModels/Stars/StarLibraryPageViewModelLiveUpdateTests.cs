using JitHub.Core.Services.Authentication;
using JitHub.Core.Services.Stars;
using JitHub.Core.Tests.TestSupport;
using JitHub.Core.ViewModels.Stars;
using Xunit;

namespace JitHub.Core.Tests.ViewModels.Stars;

/// <summary>
/// Checks how the Stars page follows changes the library reports while it is open:
/// each change moves to the UI thread, then refreshes only what changed, as account work.
/// </summary>
public sealed class StarLibraryPageViewModelLiveUpdateTests
{
    private const string RefreshTask = "stars.page_projection_refresh 42";
    private const string FullQuery = "42 All category=- search='' no-filter sort=RecentlyStarred 0+100";

    [Fact]
    public async Task SyncChange_UpdatesOnlyTheCountAndSyncState()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync(1, 2);
        harness.Library.Query = static (_, _) => Task.FromResult(
            StarLibraryData.Page(StarLibraryData.Items(9), total: 12, sync: StarLibraryData.Sync(complete: false, syncing: true)));

        harness.Library.RaiseChanged("42", StarLibraryChangeKind.Sync);

        Assert.Equal(1, harness.UiThread.PendingCount);
        Assert.Empty(harness.Tasks.Scheduled);

        harness.UiThread.RunPending();
        await harness.Tasks.RunAllAsync();

        Assert.Equal([RefreshTask], harness.Tasks.Scheduled);
        Assert.Equal(["Query 42 All category=- search='' no-filter sort=RecentlyStarred 0+1"], harness.Library.Calls);
        Assert.True(page.IsSyncing);
        Assert.Equal("12 indexed", page.ResultCountText);
        Assert.Equal(["1", "2"], page.Repositories.Select(static row => row.Key));
    }

    [Fact]
    public async Task ItemsChange_ReloadsTheRows()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync(1, 2);
        harness.Library.Query = static (_, _) => Task.FromResult(StarLibraryData.Page(StarLibraryData.Items(2, 3)));

        harness.Library.RaiseChanged("42", StarLibraryChangeKind.Items);
        harness.UiThread.RunPending();
        await harness.Tasks.RunAllAsync();

        Assert.Equal([RefreshTask], harness.Tasks.Scheduled);
        Assert.Equal([$"Query {FullQuery}"], harness.Library.Calls);
        Assert.Equal(["2", "3"], page.Repositories.Select(static row => row.Key));
    }

    [Fact]
    public async Task CategoriesChange_ReloadsNavigationThenRows()
    {
        using StarLibraryPageHarness harness = new();
        await harness.CreateLoadedAsync(1);

        harness.Library.RaiseChanged("42", StarLibraryChangeKind.Categories);
        harness.UiThread.RunPending();
        await harness.Tasks.RunAllAsync();

        Assert.Equal([RefreshTask], harness.Tasks.Scheduled);
        Assert.Equal([$"Initialize token=token user=42 query={FullQuery}", $"Query {FullQuery}"], harness.Library.Calls);
        Assert.Equal([42L], harness.Auth.TokenRequests);
    }

    [Theory]
    [InlineData(true, "Some stars could not be saved.")]
    [InlineData(false, "")]
    public async Task DegradedChange_ShowsTheLibraryMessageOnlyWhileDegraded(bool degraded, string status)
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync(1);
        page.StatusText = "old";
        harness.Library.DegradedState = new StarLibraryDegradedState(degraded, 2, "Some stars could not be saved.");

        harness.Library.RaiseChanged("42", StarLibraryChangeKind.Degraded);
        harness.UiThread.RunPending();

        Assert.Equal(status, page.StatusText);
        Assert.Equal(["GetDegradedState user=42"], harness.Library.Calls);
        Assert.Empty(harness.Tasks.Scheduled);
    }

    [Fact]
    public async Task ProjectionInvalidatedChange_DoesNothing()
    {
        using StarLibraryPageHarness harness = new();
        await harness.CreateLoadedAsync(1);

        harness.Library.RaiseChanged("42", StarLibraryChangeKind.ProjectionInvalidated);
        harness.UiThread.RunPending();

        Assert.Empty(harness.Tasks.Scheduled);
        Assert.Empty(harness.Library.Calls);
    }

    [Fact]
    public async Task ChangeForAnotherAccount_IsIgnored()
    {
        using StarLibraryPageHarness harness = new();
        await harness.CreateLoadedAsync(1);

        harness.Library.RaiseChanged("7", StarLibraryChangeKind.Items);

        Assert.Equal(0, harness.UiThread.PendingCount);
    }

    [Fact]
    public async Task ChangeAfterTheAccountChanges_FollowsTheNewAccount()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync(1);
        harness.Auth.AuthenticatedUser = new() { Id = 7, Login = "seven" };
        await page.UnstarAsync(page.Repositories[0]);
        harness.ClearRecords();

        harness.Library.RaiseChanged("42", StarLibraryChangeKind.Items);
        Assert.Equal(0, harness.UiThread.PendingCount);

        harness.Library.RaiseChanged("7", StarLibraryChangeKind.Items);
        harness.UiThread.RunPending();

        Assert.Equal(["stars.page_projection_refresh 7"], harness.Tasks.Scheduled);
    }

    [Fact]
    public async Task ChangeForThePublicLibrary_RunsAsPublicWork()
    {
        using StarLibraryPageHarness harness = new();
        harness.Auth.Token = static _ => GitHubAuthenticationConstants.PublicAccessToken;
        await harness.CreateLoadedAsync(1);

        harness.Library.RaiseChanged("public", StarLibraryChangeKind.Items);
        harness.UiThread.RunPending();

        Assert.Equal(["stars.page_projection_refresh public"], harness.Tasks.Scheduled);
    }

    [Fact]
    public async Task ChangeRejectedByTheUiThread_IsDropped()
    {
        using StarLibraryPageHarness harness = new();
        await harness.CreateLoadedAsync(1);
        harness.UiThread.Accepts = false;

        harness.Library.RaiseChanged("42", StarLibraryChangeKind.Items);

        Assert.Equal(0, harness.UiThread.PendingCount);
        Assert.Empty(harness.Tasks.Scheduled);
    }

    [Fact]
    public async Task ChangeQueuedBeforeThePageClosed_SchedulesNothing()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync(1);

        harness.Library.RaiseChanged("42", StarLibraryChangeKind.Items);
        page.Dispose();
        harness.UiThread.RunPending();
        harness.Library.RaiseChanged("42", StarLibraryChangeKind.Items);

        Assert.Equal(0, harness.UiThread.PendingCount);
        Assert.Empty(harness.Tasks.Scheduled);
    }

    [Fact]
    public void ChangeBeforeThePageLoads_IsNotHeard()
    {
        using StarLibraryPageHarness harness = new();
        harness.Create();

        harness.Library.RaiseChanged("42", StarLibraryChangeKind.Items);

        Assert.Equal(0, harness.Library.ChangedSubscriberCount);
        Assert.Equal(0, harness.UiThread.PendingCount);
    }
}
