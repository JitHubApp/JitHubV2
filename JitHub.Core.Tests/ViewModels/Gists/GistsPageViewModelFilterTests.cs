using System.Collections.Concurrent;
using System.Collections.Specialized;
using System.Diagnostics;
using JitHub.Core.Models.GitHub.Gists;
using JitHub.Core.Services.Gists;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Tests.TestSupport;
using JitHub.Core.Tests.TestSupport.Gists;
using JitHub.Core.ViewModels.Gists;
using Xunit;

namespace JitHub.Core.Tests.ViewModels.Gists;

public sealed class GistsPageViewModelFilterTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task SetVisibilityFilter_ShowsOnlyMatchingGists()
    {
        await using GistsPageHarness harness = new();
        GistsPageViewModel viewModel = await OpenMixedLibraryAsync(harness);

        viewModel.SetVisibilityFilter(GistVisibilityFilter.Secret);
        await viewModel.WaitForProjectionAsync().WaitAsync(AsyncTestWait.HangGuard);

        Assert.Equal(GistVisibilityFilter.Secret, viewModel.VisibilityFilter);
        Assert.Equal(["beta"], viewModel.Gists.Select(static row => row.StableKey));
        Assert.Equal("visibility", Assert.Single(harness.Events("gists.filter.changed")).Properties["filter_type"]);

        viewModel.SetVisibilityFilter(GistVisibilityFilter.Public);
        await viewModel.WaitForProjectionAsync().WaitAsync(AsyncTestWait.HangGuard);

        Assert.Equal(["alpha", "gamma"], viewModel.Gists.Select(static row => row.StableKey));
    }

    [Fact]
    public async Task SetVisibilityFilter_ToTheCurrentFilter_DoesNothing()
    {
        await using GistsPageHarness harness = new();
        GistsPageViewModel viewModel = await OpenMixedLibraryAsync(harness);
        int statisticsBefore = viewModel.LastProjectionApplyStatistics.OperationCount;
        List<string?> changes = [];
        viewModel.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        viewModel.SetVisibilityFilter(GistVisibilityFilter.All);

        Assert.Empty(changes);
        Assert.Empty(harness.Events("gists.filter.changed"));
        Assert.Equal(statisticsBefore, viewModel.LastProjectionApplyStatistics.OperationCount);
    }

    [Theory]
    [InlineData(GistLibrarySort.Title, new[] { "alpha", "beta", "gamma" })]
    [InlineData(GistLibrarySort.Newest, new[] { "gamma", "alpha", "beta" })]
    [InlineData(GistLibrarySort.Oldest, new[] { "beta", "alpha", "gamma" })]
    public async Task SetSort_OrdersTheRows(GistLibrarySort sort, string[] expected)
    {
        await using GistsPageHarness harness = new();
        GistsPageViewModel viewModel = await OpenMixedLibraryAsync(harness);

        viewModel.SetSort(sort);
        await viewModel.WaitForProjectionAsync().WaitAsync(AsyncTestWait.HangGuard);

        Assert.Equal(sort, viewModel.Sort);
        Assert.Equal(expected, viewModel.Gists.Select(static row => row.StableKey));
        Assert.Equal("sort", Assert.Single(harness.Events("gists.filter.changed")).Properties["filter_type"]);
    }

    [Fact]
    public async Task SetSort_ToTheCurrentSort_DoesNothing()
    {
        await using GistsPageHarness harness = new();
        GistsPageViewModel viewModel = await OpenMixedLibraryAsync(harness);

        viewModel.SetSort(GistLibrarySort.RecentlyUpdated);

        Assert.Empty(harness.Events("gists.filter.changed"));
    }

    [Fact]
    public async Task InitialOrder_IsMostRecentlyUpdatedFirst()
    {
        await using GistsPageHarness harness = new();
        GistsPageViewModel viewModel = await OpenMixedLibraryAsync(harness);

        Assert.Equal(["alpha", "gamma", "beta"], viewModel.Gists.Select(static row => row.StableKey));
    }

    [Fact]
    public async Task SearchText_FiltersAfterAPauseAndReportsOnce()
    {
        await using GistsPageHarness harness = new();
        GistsPageViewModel viewModel = await OpenMixedLibraryAsync(harness);
        Stopwatch typing = Stopwatch.StartNew();

        viewModel.SearchText = "g";
        viewModel.SearchText = "ga";
        viewModel.SearchText = "gam";
        Assert.Equal(3, viewModel.Gists.Count);
        await AsyncTestWait.UntilAsync(() => harness.Events("gists.filter.changed").Length > 0, "the search to apply");

        Assert.True(typing.Elapsed >= TimeSpan.FromMilliseconds(130), $"Search applied after {typing.Elapsed}.");
        Assert.Equal(["gamma"], viewModel.Gists.Select(static row => row.StableKey));
        Assert.Equal("search", Assert.Single(harness.Events("gists.filter.changed")).Properties["filter_type"]);
    }

    [Fact]
    public async Task SearchText_MatchesFileNamesAndLanguages()
    {
        await using GistsPageHarness harness = new();
        GistsPageViewModel viewModel = await OpenMixedLibraryAsync(harness);

        viewModel.SearchText = "python";
        await AsyncTestWait.UntilAsync(() => harness.Events("gists.filter.changed").Length > 0, "the search to apply");

        Assert.Equal(["beta"], viewModel.Gists.Select(static row => row.StableKey));
    }

    [Fact]
    public async Task Filtering_KeepsTheSameRowsInsteadOfRebuildingTheList()
    {
        await using GistsPageHarness harness = new();
        GistsPageViewModel viewModel = await OpenMixedLibraryAsync(harness);
        GistViewItem alpha = viewModel.Gists.Single(static row => row.StableKey == "alpha");
        ConcurrentQueue<NotifyCollectionChangedAction> actions = new();
        viewModel.Gists.CollectionChanged += (_, args) => actions.Enqueue(args.Action);

        viewModel.SetVisibilityFilter(GistVisibilityFilter.Public);
        await viewModel.WaitForProjectionAsync().WaitAsync(AsyncTestWait.HangGuard);
        viewModel.SetSort(GistLibrarySort.Title);
        await viewModel.WaitForProjectionAsync().WaitAsync(AsyncTestWait.HangGuard);
        viewModel.SetVisibilityFilter(GistVisibilityFilter.All);
        await viewModel.WaitForProjectionAsync().WaitAsync(AsyncTestWait.HangGuard);

        Assert.DoesNotContain(NotifyCollectionChangedAction.Reset, actions);
        Assert.Same(alpha, viewModel.Gists[0]);
        Assert.Equal(["alpha", "beta", "gamma"], viewModel.Gists.Select(static row => row.StableKey));
    }

    [Fact]
    public async Task Filtering_KeepsAHiddenSelection()
    {
        await using GistsPageHarness harness = new();
        GistsPageViewModel viewModel = await OpenMixedLibraryAsync(harness);
        GistViewItem beta = viewModel.Gists.Single(static row => row.StableKey == "beta");
        viewModel.SelectedGistItem = beta;

        viewModel.SetVisibilityFilter(GistVisibilityFilter.Public);
        await viewModel.WaitForProjectionAsync().WaitAsync(AsyncTestWait.HangGuard);

        Assert.DoesNotContain(beta, viewModel.Gists);
        Assert.Same(beta, viewModel.SelectedGistItem);
    }

    [Fact]
    public async Task Filtering_ThatHidesEveryGist_ShowsTheEmptyState()
    {
        await using GistsPageHarness harness = new();
        GistsPageViewModel viewModel = await OpenMixedLibraryAsync(harness);

        viewModel.SearchText = "nothing matches";
        await AsyncTestWait.UntilAsync(() => harness.Events("gists.filter.changed").Length > 0, "the search to apply");

        Assert.Empty(viewModel.Gists);
        Assert.True(viewModel.IsEmpty);
    }

    [Fact]
    public async Task Projection_RaisesApplyingAndAppliedAroundItsChanges()
    {
        await using GistsPageHarness harness = new();
        GistsPageViewModel viewModel = await OpenMixedLibraryAsync(harness);
        ConcurrentQueue<string> order = new();
        viewModel.VisibleProjectionApplying += (sender, _) => order.Enqueue(ReferenceEquals(sender, viewModel) ? "applying" : "applying from another sender");
        viewModel.VisibleProjectionApplied += (sender, _) => order.Enqueue(ReferenceEquals(sender, viewModel) ? "applied" : "applied from another sender");
        viewModel.Gists.CollectionChanged += (_, args) => order.Enqueue(args.Action.ToString());

        viewModel.SetVisibilityFilter(GistVisibilityFilter.Public);
        await viewModel.WaitForProjectionAsync().WaitAsync(AsyncTestWait.HangGuard);

        Assert.Equal(["applying", "Remove", "applied"], order);
    }

    [Fact]
    public async Task Projection_WhenAnApplyingHandlerThrows_LeavesTheRowsAndSkipsApplied()
    {
        await using GistsPageHarness harness = new();
        GistsPageViewModel viewModel = await OpenMixedLibraryAsync(harness);
        string[] before = [.. viewModel.Gists.Select(static row => row.StableKey)];
        bool throwOnApplying = true;
        int applied = 0;
        viewModel.VisibleProjectionApplying += (_, _) =>
        {
            if (throwOnApplying)
            {
                throw new InvalidOperationException("Injected projection failure.");
            }
        };
        viewModel.VisibleProjectionApplied += (_, _) => applied++;

        viewModel.SetSort(GistLibrarySort.Title);
        await Assert.ThrowsAsync<InvalidOperationException>(() => viewModel.WaitForProjectionAsync());

        Assert.Equal(0, applied);
        Assert.Equal(before, viewModel.Gists.Select(static row => row.StableKey));

        throwOnApplying = false;
        viewModel.SetSort(GistLibrarySort.Newest);
        await viewModel.WaitForProjectionAsync().WaitAsync(AsyncTestWait.HangGuard);

        Assert.Equal(1, applied);
    }

    [Fact]
    public async Task LargeLibrary_UsesBudgetedProjectionAndPreservesKeyedSelectionAcrossReorder()
    {
        await using GistsPageHarness harness = new();
        GitHubGist[] cached = Enumerable.Range(1, 5001)
            .Select(index => GistTestData.Gist($"gist-{index:D5}", $"Gist {5002 - index:D5}"))
            .ToArray();
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = new GistCachedLibrarySnapshot(cached, 51, true, CacheState.Fresh);
        GistsPageViewModel viewModel = harness.Create();
        Stopwatch stopwatch = Stopwatch.StartNew();

        await viewModel.InitializeAsync();

        stopwatch.Stop();
        Assert.Equal(5001, viewModel.Gists.Count);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(5), $"Projection took {stopwatch.Elapsed}.");
        Assert.True(viewModel.LastProjectionApplyStatistics.YieldCount > 0);
        Assert.InRange(
            viewModel.LastProjectionApplyStatistics.MaximumOperationsInSlice,
            1,
            GistProjectionApplyPolicy.MaximumOperationsPerSlice);

        GistViewItem selected = viewModel.Gists[2500];
        viewModel.SelectedGistItem = selected;
        viewModel.SetSort(GistLibrarySort.Title);
        await viewModel.WaitForProjectionAsync().WaitAsync(AsyncTestWait.HangGuard);

        Assert.Same(selected, viewModel.SelectedGistItem);
        Assert.Contains(viewModel.Gists, item => ReferenceEquals(item, selected));
        Assert.Equal(5001, viewModel.Gists.Count);
    }

    [Fact]
    public async Task ProjectionStatistics_CountEveryRowOperation()
    {
        await using GistsPageHarness harness = new();
        GistsPageViewModel viewModel = await OpenMixedLibraryAsync(harness);

        viewModel.SetVisibilityFilter(GistVisibilityFilter.Public);
        await viewModel.WaitForProjectionAsync().WaitAsync(AsyncTestWait.HangGuard);

        GistProjectionApplyStatistics statistics = viewModel.LastProjectionApplyStatistics;
        Assert.Equal(2, statistics.ItemCount);
        Assert.Equal(3 + 2 + 3, statistics.OperationCount);
        Assert.InRange(statistics.MaximumOperationsInSlice, 1, 8);
    }

    [Fact]
    public async Task RapidSortChanges_EndInTheLastSort()
    {
        await using GistsPageHarness harness = new();
        GistsPageViewModel viewModel = await OpenMixedLibraryAsync(harness);

        viewModel.SetSort(GistLibrarySort.Title);
        viewModel.SetSort(GistLibrarySort.Oldest);
        await viewModel.WaitForProjectionAsync().WaitAsync(AsyncTestWait.HangGuard);

        Assert.Equal(["beta", "alpha", "gamma"], viewModel.Gists.Select(static row => row.StableKey));
    }

    private static async Task<GistsPageViewModel> OpenMixedLibraryAsync(GistsPageHarness harness)
    {
        GitHubGist alpha = GistTestData.Gist("alpha", "Alpha notes", createdAt: Now.AddDays(-2), updatedAt: Now.AddMinutes(-1));
        GitHubGist beta = GistTestData.GistWithFiles("beta", "Beta script", GistTestData.File("run.py", "print()", "Python"));
        beta.Public = false;
        beta.CreatedAt = Now.AddDays(-3);
        beta.UpdatedAt = Now.AddMinutes(-3);
        GitHubGist gamma = GistTestData.Gist("gamma", "Gamma list", createdAt: Now.AddDays(-1), updatedAt: Now.AddMinutes(-2));
        harness.Service.CachedLibrary = GistTestData.Cached([alpha, beta, gamma]);
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedDetailIsFresh = true;
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();
        return viewModel;
    }
}
