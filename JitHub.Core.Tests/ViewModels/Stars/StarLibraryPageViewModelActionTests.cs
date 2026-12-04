using JitHub.Core.Services.GitHub.Transport;
using JitHub.Core.Services.Stars;
using JitHub.Core.Tests.TestSupport;
using JitHub.Core.ViewModels.Stars;
using Xunit;

namespace JitHub.Core.Tests.ViewModels.Stars;

/// <summary>
/// Checks what the Stars page does with its rows: loading more, opening, prefetching,
/// copying, unstarring and adding to or removing from categories.
/// </summary>
public sealed class StarLibraryPageViewModelActionTests
{
    private const string FullQuery = "42 All category=- search='' no-filter sort=RecentlyStarred 0+100";

    [Fact]
    public async Task LoadMore_AddsOnlyRowsThatAreNotShownYet()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await LoadWithMoreAsync(harness);
        harness.Library.Query = static (_, _) => Task.FromResult(StarLibraryData.Page(StarLibraryData.Items(2, 3, 4), total: 9));

        await page.LoadMoreAsync();

        Assert.Equal(["Query 42 All category=- search='' no-filter sort=RecentlyStarred 2+100"], harness.Library.Calls);
        Assert.Equal(["1", "2", "3", "4"], page.Repositories.Select(static row => row.Key));
        Assert.False(page.HasMore);
        Assert.Equal("5 stars", page.ResultCountText);
    }

    [Fact]
    public async Task LoadMore_DoesNothingWithoutMoreRowsOrWhileLoading()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel loaded = await harness.CreateLoadedAsync(1);

        await loaded.LoadMoreAsync();

        Assert.Empty(harness.Library.Calls);

        StarLibraryPageViewModel loading = await LoadWithMoreAsync(harness);
        loading.IsLoading = true;
        await loading.LoadMoreAsync();

        Assert.Empty(harness.Library.Calls);
    }

    [Fact]
    public async Task OpenRepository_OpensTheRowAndReportsIt()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync(1, 2);

        page.OpenRepository(null);
        page.OpenRepository(page.Repositories[1]);

        Assert.Equal(["OpenRepository 2"], harness.Navigator.Calls);
        Assert.Equal(["action=open_repository result=success"], harness.Events("stars.action.executed"));
    }

    [Fact]
    public async Task OpenOwner_OpensTheOwnersProfileFromStars()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync(1);

        page.OpenOwner(null);
        page.OpenOwner(StarRepositoryViewItem.FromItem(new StarLibraryItem(StarLibraryData.Repository(5, owner: " "), StarLibraryData.Created, [])));
        page.OpenOwner(page.Repositories[0]);

        Assert.Equal(["OpenUserProfile octo stars"], harness.Navigator.Calls);
        Assert.Equal(["action=open_owner result=success"], harness.Events("stars.action.executed"));
    }

    [Fact]
    public async Task PrefetchRepository_UsesThePageLifetime()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync(1);

        await page.PrefetchRepositoryAsync(null);
        await page.PrefetchRepositoryAsync(page.Repositories[0]);

        Assert.Equal(["PrefetchRepositoryCode 1"], harness.Navigator.Calls);
        CancellationToken token = Assert.Single(harness.Navigator.PrefetchTokens);
        Assert.True(token.CanBeCanceled);
        Assert.False(token.IsCancellationRequested);

        page.Dispose();

        Assert.True(token.IsCancellationRequested);
        Assert.DoesNotContain(harness.Telemetry.Events, static item => item.Name == "stars.action.executed");
    }

    [Theory]
    [InlineData(null, "1")]
    [InlineData(2, "1,2")]
    [InlineData(10, "1,2,3")]
    [InlineData(0, "")]
    [InlineData(-1, "")]
    public async Task PrefetchLikelyRepositories_PrefetchesTheFirstRows(int? count, string expected)
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync(1, 2, 3);

        await (count is int value ? page.PrefetchLikelyRepositoriesAsync(value) : page.PrefetchLikelyRepositoriesAsync());

        Assert.Equal(
            expected,
            string.Join(',', harness.Navigator.Calls.Select(static call => call["PrefetchRepositoryCode ".Length..])));
    }

    [Fact]
    public async Task CopyRepositoryLink_WithoutALinkDoesNothing()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync(1);
        StarLibraryItem noLink = new(new() { Id = 8, Name = "x", FullName = "o/x", HtmlUrl = " " }, StarLibraryData.Created, []);

        page.CopyRepositoryLink(null);
        page.CopyRepositoryLink(StarRepositoryViewItem.FromItem(noLink));

        Assert.Equal(string.Empty, page.StatusText);
        Assert.Empty(harness.Events("stars.action.executed"));
    }

    [Fact]
    public async Task CopyRepositoryLink_SaysWhetherTheLinkWasCopied()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync(1);

        page.CopyRepositoryLink(page.Repositories[0]);

        string result = page.StatusText switch
        {
            "Repository link copied." => "success",
            "The repository link could not be copied." => "error",
            _ => throw new Xunit.Sdk.XunitException($"Unexpected status '{page.StatusText}'.")
        };
        Assert.Equal([$"action=copy_link result={result}"], harness.Events("stars.action.executed"));
    }

    [Fact]
    public async Task Unstar_UnstarsReloadsAndReturnsWhatUndoNeeds()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync();
        StarCategory tools = StarLibraryData.Category("c1", "Tools");
        StarCategory docs = StarLibraryData.Category("c2", "Docs");
        StarRepositoryViewItem row = StarRepositoryViewItem.FromItem(StarLibraryData.Item(1, tools, docs));

        Assert.Null(await page.UnstarAsync(null));
        Assert.Empty(harness.Auth.TokenRequests);

        StarUndoState? undo = await page.UnstarAsync(row);

        Assert.NotNull(undo);
        Assert.Same(row.Item, undo.Item);
        Assert.Equal(["c1", "c2"], undo.CategoryIds);
        Assert.Equal([42L], harness.Auth.TokenRequests);
        Assert.Equal(["Unstar token=token user=42 repository=1", $"Query {FullQuery}"], harness.Library.Calls);
        Assert.Equal("Unstarred octo/repo1.", page.StatusText);
    }

    [Fact]
    public async Task Unstar_WithoutATokenStopsBeforeUnstarring()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync(1);
        harness.Auth.Token = static _ => null;

        GitHubAuthenticationException error = await Assert.ThrowsAsync<GitHubAuthenticationException>(
            () => page.UnstarAsync(page.Repositories[0]));

        Assert.Equal("GitHub authentication is unavailable.", error.Message);
        Assert.Empty(harness.Library.Calls);
        Assert.Equal(string.Empty, page.StatusText);
    }

    [Fact]
    public async Task Unstar_FailureLeavesTheRowsAndStatus()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync(1);
        harness.Library.Mutation = static _ => Task.FromException(new InvalidOperationException("offline"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => page.UnstarAsync(page.Repositories[0]));

        Assert.Equal(["Unstar token=token user=42 repository=1"], harness.Library.Calls);
        Assert.Equal(string.Empty, page.StatusText);
        Assert.Single(page.Repositories);
    }

    [Fact]
    public async Task Unstar_BeforeThePageLoadsDoesNotQuery()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = harness.Create();

        await page.UnstarAsync(StarRepositoryViewItem.FromItem(StarLibraryData.Item(3)));

        Assert.Equal(["Unstar token=token user=42 repository=3"], harness.Library.Calls);
        Assert.Equal("Unstarred octo/repo3.", page.StatusText);
    }

    [Theory]
    [InlineData(1, "Unstarred 1 repositories.")]
    [InlineData(3, "Unstarred 3 repositories.")]
    public async Task UnstarMany_UnstarsEachThenReloadsOnce(int count, string status)
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync(1, 2, 3);

        await page.UnstarManyAsync(page.Repositories.Take(count).ToArray());

        Assert.Equal([42L], harness.Auth.TokenRequests);
        Assert.Equal(
            Enumerable.Range(1, count).Select(static id => $"Unstar token=token user=42 repository={id}").Append($"Query {FullQuery}"),
            harness.Library.Calls);
        Assert.Equal(status, page.StatusText);
    }

    [Fact]
    public async Task UndoUnstar_RestoresTheStarAndItsCategories()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync(1);

        await page.UndoUnstarAsync(null);
        Assert.Empty(harness.Auth.TokenRequests);

        await page.UndoUnstarAsync(new StarUndoState(StarLibraryData.Item(4), ["c1", "c2"]));

        Assert.Equal([42L], harness.Auth.TokenRequests);
        Assert.Equal(
            ["RestoreStar token=token user=42 repository=4 categories=c1,c2", $"Query {FullQuery}"],
            harness.Library.Calls);
        Assert.Equal("Restored octo/repo4.", page.StatusText);
    }

    [Fact]
    public async Task AddToCategory_AddsEachRepositoryOnceAndSaysHowMany()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync(1, 2);

        await page.AddToCategoryAsync("c1", []);
        Assert.Empty(harness.Library.Calls);

        await page.AddToCategoryAsync("c1", [page.Repositories[0], page.Repositories[0], page.Repositories[1]]);

        Assert.Equal(
            [
                "AddToCategory user=42 id=c1 repositories=1,2",
                $"Initialize token=token user=42 query={FullQuery}",
                $"Query {FullQuery}"
            ],
            harness.Library.Calls);
        Assert.Equal("Added 2 repositories to category.", page.StatusText);

        await page.AddToCategoryAsync("c1", [page.Repositories[1]]);

        Assert.Equal("Added to category.", page.StatusText);
    }

    [Fact]
    public async Task RemoveFromCurrentCategory_OnlyWorksInACategory()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateHydratedAsync(
            StarLibraryData.Snapshot(categories: [StarLibraryData.Category("c1", "Tools")]),
            1,
            2);

        await page.RemoveFromCurrentCategoryAsync(page.Repositories);
        Assert.Empty(harness.Library.Calls);

        page.SelectedNavigationItem = page.NavigationItems[5];
        await page.RemoveFromCurrentCategoryAsync(page.Repositories);
        await page.RemoveFromCurrentCategoryAsync([]);

        Assert.Equal(
            [
                "RemoveFromCategory user=42 id=c1 repositories=1,2",
                "Initialize token=token user=42 query=42 All category=c1 search='' no-filter sort=RecentlyStarred 0+100",
                "Query 42 All category=c1 search='' no-filter sort=RecentlyStarred 0+100",
                "RemoveFromCategory user=42 id=c1 repositories=",
                "Initialize token=token user=42 query=42 All category=c1 search='' no-filter sort=RecentlyStarred 0+100",
                "Query 42 All category=c1 search='' no-filter sort=RecentlyStarred 0+100"
            ],
            harness.Library.Calls);
    }

    private static async Task<StarLibraryPageViewModel> LoadWithMoreAsync(StarLibraryPageHarness harness)
    {
        harness.Library.CachedPage = static (_, _) => Task.FromResult(
            StarLibraryData.Page(StarLibraryData.Items(1, 2), total: 5, hasMore: true));
        StarLibraryPageViewModel page = harness.Create();
        await page.InitializeAsync();
        harness.Tasks.DiscardPending();
        harness.ClearRecords();
        return page;
    }
}
