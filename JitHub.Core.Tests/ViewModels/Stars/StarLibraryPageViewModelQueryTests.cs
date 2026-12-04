using System.Diagnostics;
using JitHub.Core.Services.Stars;
using JitHub.Core.Tests.TestSupport;
using JitHub.Core.ViewModels.Stars;
using Xunit;

namespace JitHub.Core.Tests.ViewModels.Stars;

/// <summary>
/// Checks how search, sort, filters and smart lists turn into library queries, chips,
/// counts, empty-page text and telemetry.
/// </summary>
public sealed class StarLibraryPageViewModelQueryTests
{
    private const string QueryTask = "stars.page_query_projection 42";

    [Theory]
    [InlineData("Language", "C#", "languages=[C#]", "language")]
    [InlineData("Owner", "octo", "owners=[octo]", "owner")]
    [InlineData("Topic", "cli", "topics=[cli]", "topic")]
    [InlineData("Visibility", "Public", "private=no", "visibility")]
    [InlineData("Visibility", "PRIVATE", "private=yes", "visibility")]
    [InlineData("Kind", "Sources", "fork=no", "kind")]
    [InlineData("Kind", "forks", "fork=yes", "kind")]
    [InlineData("Activity", "Active", "archived=no", "activity")]
    [InlineData("Activity", "Archived", "archived=yes", "activity")]
    [InlineData("CategoryState", "Categorized", "categorized=yes", "category")]
    [InlineData("CategoryState", "uncategorized", "categorized=no", "category")]
    public async Task ChangingAFilter_QueriesTheLibraryOnceForTheAccount(
        string field,
        string value,
        string filter,
        string chip)
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync(1, 2);

        SetFilter(page, field, value);

        Assert.Equal([QueryTask], harness.Tasks.Scheduled);
        Assert.Empty(harness.Library.Calls);

        await harness.Tasks.RunAllAsync();

        Assert.Equal([$"Query 42 All category=- search='' {filter} sort=RecentlyStarred 0+100"], harness.Library.Calls);
        Assert.Equal([$"{chip} {value}"], page.ActiveFilterChips.Select(static item => $"{item.Id} {item.Label}"));
        Assert.True(page.HasActiveFilters);
        Assert.Equal([$"filter_type={chip} result=success sort=null"], harness.Events("stars.filter.changed"));
        Assert.Empty(harness.Events("stars.sort.changed"));
        Assert.Equal(["stars.page_query_projection completed"], harness.Tasks.Outcomes);
    }

    [Fact]
    public async Task ChangingAFilter_ReportsHowLongTheQueryTook()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync(1);

        page.SelectedTopic = "cli";
        await harness.Tasks.RunAllAsync();

        RecordedTelemetryEvent changed = harness.Telemetry.Events.Single(static item => item.Name == "stars.filter.changed");
        Assert.False(string.IsNullOrWhiteSpace(changed.Properties["duration_bucket"]));
        Assert.Equal(["duration_bucket", "filter_type", "result", "sort"], changed.Properties.Keys.Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(2, "MostStars", "most_stars")]
    [InlineData(4, "LeastRecentlyActive", "least_recently_active")]
    public async Task ChangingSort_QueriesInThatOrderAndReportsTheSort(int option, string sort, string reported)
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync(1);

        page.SelectedSortOption = page.SortOptions[option];
        await harness.Tasks.RunAllAsync();

        Assert.Equal([QueryTask], harness.Tasks.Scheduled);
        Assert.Equal([$"Query 42 All category=- search='' no-filter sort={sort} 0+100"], harness.Library.Calls);
        Assert.Equal([$"filter_type=null result=success sort={reported}"], harness.Events("stars.sort.changed"));
        Assert.Empty(harness.Events("stars.filter.changed"));
        Assert.Empty(page.ActiveFilterChips);
    }

    [Theory]
    [InlineData("smart:recently-active", 2, "RecentlyActive", "RecentlyActive")]
    [InlineData("smart:recently-starred", 3, "RecentlyStarred", "RecentlyStarred")]
    [InlineData("smart:archived", 3, "Archived", "Name")]
    [InlineData("smart:uncategorized", 2, "Uncategorized", "MostStars")]
    [InlineData("smart:all", 4, "All", "LeastRecentlyActive")]
    public async Task SmartLists_OverrideTheChosenSortOnlyForRecentLists(
        string navigationId,
        int sortOption,
        string smartList,
        string sort)
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync(1);

        page.SelectedSortOption = page.SortOptions[sortOption];
        page.SelectedNavigationItem = page.NavigationItems.Single(item => item.Id == navigationId);
        await harness.Tasks.RunAllAsync();

        Assert.Equal($"Query 42 {smartList} category=- search='' no-filter sort={sort} 0+100", harness.Library.Calls[^1]);
        Assert.Equal(navigationId, harness.Session.SelectedNavigationId);
    }

    [Fact]
    public async Task ChoosingASmartList_ReportsANavigationFilter()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync(1);

        page.SelectedNavigationItem = page.NavigationItems[4];
        await harness.Tasks.RunAllAsync();

        Assert.Equal([QueryTask], harness.Tasks.Scheduled);
        Assert.Equal(["filter_type=navigation result=success sort=null"], harness.Events("stars.filter.changed"));
    }

    [Fact]
    public async Task ChoosingNoNavigationItem_QueriesNothing()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync(1);

        page.SelectedNavigationItem = null;

        Assert.Empty(harness.Tasks.Scheduled);
        Assert.Equal("smart:all", harness.Session.SelectedNavigationId);
        Assert.Equal("All stars", page.CurrentViewTitle);
    }

    [Fact]
    public async Task Search_WaitsAndOnlyTheLastSearchQueries()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync(1);

        page.SearchText = "a";
        page.SearchText = "ab";
        Stopwatch elapsed = Stopwatch.StartNew();
        await harness.Tasks.RunAllAsync();

        Assert.True(elapsed.Elapsed >= TimeSpan.FromMilliseconds(150), $"Waited only {elapsed.Elapsed}.");
        Assert.Equal([QueryTask, QueryTask], harness.Tasks.Scheduled);
        Assert.Equal(
            ["stars.page_query_projection cancelled", "stars.page_query_projection completed"],
            harness.Tasks.Outcomes);
        Assert.Equal(["Query 42 All category=- search='ab' no-filter sort=RecentlyStarred 0+100"], harness.Library.Calls);
        Assert.Equal(["filter_type=search result=success sort=null"], harness.Events("stars.filter.changed"));
    }

    [Fact]
    public async Task Search_ClosingThePageCancelsTheWait()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync(1);

        page.SearchText = "a";
        page.Dispose();
        await harness.Tasks.RunAllAsync();

        Assert.Equal(["stars.page_query_projection cancelled"], harness.Tasks.Outcomes);
        Assert.Empty(harness.Library.Calls);
    }

    [Fact]
    public async Task ClearFilters_ResetsEveryFilterWithOneQuery()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync(1);
        SetEveryFilter(page);
        await harness.Tasks.RunAllAsync();
        Assert.Equal(7, page.ActiveFilterChips.Count);
        harness.ClearRecords();

        page.ClearFilters();

        Assert.Equal("All languages", page.SelectedLanguage);
        Assert.Equal("All owners", page.SelectedOwner);
        Assert.Equal("All topics", page.SelectedTopic);
        Assert.Equal("All visibility", page.SelectedVisibility);
        Assert.Equal("All repositories", page.SelectedKind);
        Assert.Equal("Active and archived", page.SelectedActivity);
        Assert.Equal("Any category", page.SelectedCategoryState);
        Assert.Equal("All languages", harness.Session.Language);
        Assert.Equal("Any category", harness.Session.CategoryState);
        Assert.Equal([QueryTask], harness.Tasks.Scheduled);

        await harness.Tasks.RunAllAsync();

        Assert.Empty(page.ActiveFilterChips);
        Assert.False(page.HasActiveFilters);
        Assert.Equal(["Query 42 All category=- search='' no-filter sort=RecentlyStarred 0+100"], harness.Library.Calls);
        Assert.Equal(["filter_type=clear result=success sort=null"], harness.Events("stars.filter.changed"));
    }

    [Theory]
    [InlineData("language", "Language", "All languages")]
    [InlineData("owner", "Owner", "All owners")]
    [InlineData("topic", "Topic", "All topics")]
    [InlineData("visibility", "Visibility", "All visibility")]
    [InlineData("kind", "Kind", "All repositories")]
    [InlineData("activity", "Activity", "Active and archived")]
    [InlineData("category", "CategoryState", "Any category")]
    public async Task RemoveFilter_ResetsOnlyThatFilter(string id, string field, string reset)
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync(1);
        SetEveryFilter(page);
        await harness.Tasks.RunAllAsync();
        harness.ClearRecords();

        page.RemoveFilter(id);

        Assert.Equal(reset, GetFilter(page, field));
        Assert.Equal(6, EveryFilter(page).Count(value => !value.StartsWith("All", StringComparison.Ordinal) && value is not "Any category" and not "Active and archived"));
        Assert.Equal([QueryTask], harness.Tasks.Scheduled);

        await harness.Tasks.RunAllAsync();

        Assert.Equal(6, page.ActiveFilterChips.Count);
        Assert.DoesNotContain(page.ActiveFilterChips, chip => chip.Id == id);
        Assert.Equal([$"filter_type={id} result=success sort=null"], harness.Events("stars.filter.changed"));
    }

    [Fact]
    public async Task RemoveFilter_UnknownFilterStillQueries()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync(1);
        page.SelectedLanguage = "Go";
        await harness.Tasks.RunAllAsync();
        harness.ClearRecords();

        page.RemoveFilter("size");
        await harness.Tasks.RunAllAsync();

        Assert.Equal("Go", page.SelectedLanguage);
        Assert.Equal(["filter_type=size result=success sort=null"], harness.Events("stars.filter.changed"));
    }

    [Fact]
    public async Task FilterChip_RemovesItsFilterAndNamesItselfForAccessibility()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync(1);
        page.SelectedLanguage = "C#";
        await harness.Tasks.RunAllAsync();
        harness.ClearRecords();
        StarFilterChipViewItem chip = Assert.Single(page.ActiveFilterChips);

        Assert.Equal("StarsFilterChip_language", chip.AutomationId);
        Assert.Equal("Remove filter C#", chip.AutomationName);
        Assert.True(chip.RemoveCommand.CanExecute(null));

        chip.RemoveCommand.Execute(null);

        Assert.Equal("All languages", page.SelectedLanguage);
        Assert.Equal([QueryTask], harness.Tasks.Scheduled);
    }

    [Theory]
    [InlineData("Language", "all LANGUAGES")]
    [InlineData("Owner", "  ")]
    [InlineData("Topic", "ALL TOPICS")]
    [InlineData("Visibility", "all visibility")]
    [InlineData("Kind", "unknown")]
    public async Task DefaultOrUnknownValues_AreNotFilters(string field, string value)
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync(1);

        SetFilter(page, field, value);
        await harness.Tasks.RunAllAsync();

        Assert.EndsWith("no-filter sort=RecentlyStarred 0+100", harness.Library.Calls.Single(), StringComparison.Ordinal);
        if (field is "Kind")
        {
            Assert.Equal(["kind unknown"], page.ActiveFilterChips.Select(static item => $"{item.Id} {item.Label}"));
        }
        else
        {
            Assert.Empty(page.ActiveFilterChips);
        }
    }

    [Fact]
    public async Task EmptyPage_WithASearchSaysNothingMatches()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateHydratedAsync(
            StarLibraryData.Snapshot(categories: [StarLibraryData.Category("c1", "Tools")]));
        harness.Library.Query = static (_, _) => Task.FromResult(StarLibraryData.Page(sync: StarLibraryData.Sync(error: "offline")));
        page.SelectedNavigationItem = page.NavigationItems.Single(static item => item.Id == "category:c1");

        page.SearchText = "zzz";
        await harness.Tasks.RunAllAsync();

        Assert.True(page.IsEmpty);
        Assert.Equal("No matching stars", page.EmptyTitle);
        Assert.Equal("Try a different search or clear one of the active filters.", page.EmptyMessage);
    }

    [Fact]
    public async Task EmptyPage_WithAFilterSaysNothingMatches()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync();

        page.SelectedOwner = "octo";
        await harness.Tasks.RunAllAsync();

        Assert.Equal("No matching stars", page.EmptyTitle);
        Assert.Equal("Try a different search or clear one of the active filters.", page.EmptyMessage);
    }

    [Fact]
    public async Task EmptyPage_InACategorySaysTheCategoryIsEmpty()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateHydratedAsync(
            StarLibraryData.Snapshot(categories: [StarLibraryData.Category("c1", "Tools")]));
        harness.Library.Query = static (_, _) => Task.FromResult(StarLibraryData.Page(sync: StarLibraryData.Sync(error: "offline")));

        page.SelectedNavigationItem = page.NavigationItems.Single(static item => item.Id == "category:c1");
        await harness.Tasks.RunAllAsync();

        Assert.Equal(["Query 42 All category=c1 search='' no-filter sort=RecentlyStarred 0+100"], harness.Library.Calls);
        Assert.Equal("This category is empty", page.EmptyTitle);
        Assert.Equal("Drag repositories here or use Add to category from the list.", page.EmptyMessage);
    }

    [Fact]
    public async Task EmptyPage_AfterASyncErrorSaysStarsAreOffline()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync();
        harness.Library.Query = static (_, _) => Task.FromResult(StarLibraryData.Page(sync: StarLibraryData.Sync(error: "offline")));

        page.SelectedSortOption = page.SortOptions[3];
        await harness.Tasks.RunAllAsync();

        Assert.Equal("Stars are unavailable offline", page.EmptyTitle);
        Assert.Equal("JitHub will update this library automatically when GitHub is reachable.", page.EmptyMessage);
    }

    [Theory]
    [InlineData(0, true, "0 stars")]
    [InlineData(1, true, "1 star")]
    [InlineData(2, true, "2 stars")]
    [InlineData(1, false, "1 indexed")]
    [InlineData(25, false, "25 indexed")]
    public async Task ResultCount_SaysWhetherTheLibraryIsComplete(int total, bool complete, string text)
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync(1);
        harness.Library.Query = (_, _) => Task.FromResult(
            StarLibraryData.Page(StarLibraryData.Items(1), total: total, hasMore: true, sync: StarLibraryData.Sync(complete: complete, syncing: true)));

        page.SelectedSortOption = page.SortOptions[3];
        await harness.Tasks.RunAllAsync();

        Assert.Equal(text, page.ResultCountText);
        Assert.True(page.HasMore);
        Assert.True(page.IsSyncing);
        Assert.False(page.IsEmpty);
    }

    [Fact]
    public async Task Refresh_KeepsRowsThatStayAndAsksForEveryLoadedRow()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync(1, 2);
        StarRepositoryViewItem kept = page.Repositories[1];
        StarLibraryItem[] many = StarLibraryData.Items(Enumerable.Range(2, 120).Select(static id => (long)id).ToArray());
        harness.Library.Query = (_, _) => Task.FromResult(StarLibraryData.Page(many));

        page.SelectedSortOption = page.SortOptions[3];
        await harness.Tasks.RunAllAsync();

        Assert.Equal(120, page.Repositories.Count);
        Assert.Same(kept, page.Repositories[0]);

        page.SelectedSortOption = page.SortOptions[2];
        await harness.Tasks.RunAllAsync();

        Assert.EndsWith(" 0+120", harness.Library.Calls[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Refresh_WhileAnotherRefreshRunsIsDeferred()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync(1);
        TaskCompletionSource<StarLibraryPage> firstQuery = new(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Library.Query = (_, _) => firstQuery.Task;

        page.SelectedLanguage = "Go";
        page.SelectedOwner = "octo";
        Task first = harness.Tasks.StartNextAsync();
        await harness.Tasks.StartNextAsync();
        firstQuery.SetResult(StarLibraryData.Page(StarLibraryData.Items(1)));
        await first;

        Assert.Equal(
            ["filter_type=owner result=deferred sort=null", "filter_type=language result=success sort=null"],
            harness.Events("stars.filter.changed"));
        Assert.Single(harness.Library.Calls);
    }

    [Fact]
    public async Task Refresh_FailureIsReportedAsAnError()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync(1);
        harness.Library.Query = static (_, _) => Task.FromException<StarLibraryPage>(new InvalidOperationException("broken"));

        page.SelectedLanguage = "Go";
        await harness.Tasks.RunAllAsync();
        harness.Library.Query = static (_, _) => Task.FromResult(StarLibraryData.Page(StarLibraryData.Items(1)));
        page.SelectedOwner = "octo";
        await harness.Tasks.RunAllAsync();

        Assert.Equal(
            ["stars.page_query_projection failed: InvalidOperationException", "stars.page_query_projection completed"],
            harness.Tasks.Outcomes);
        Assert.Equal(
            ["filter_type=language result=error sort=null", "filter_type=owner result=success sort=null"],
            harness.Events("stars.filter.changed"));
    }

    [Fact]
    public async Task Refresh_CancelledIsReportedAsCancelled()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateLoadedAsync(1);
        harness.Library.Query = static (_, _) => Task.FromException<StarLibraryPage>(new OperationCanceledException());

        page.SelectedSortOption = page.SortOptions[3];
        await harness.Tasks.RunAllAsync();

        Assert.Equal(["stars.page_query_projection cancelled"], harness.Tasks.Outcomes);
        Assert.Equal(["filter_type=null result=cancelled sort=name"], harness.Events("stars.sort.changed"));
    }

    private static void SetEveryFilter(StarLibraryPageViewModel page)
    {
        page.SelectedLanguage = "C#";
        page.SelectedOwner = "octo";
        page.SelectedTopic = "cli";
        page.SelectedVisibility = "Private";
        page.SelectedKind = "Forks";
        page.SelectedActivity = "Archived";
        page.SelectedCategoryState = "Categorized";
    }

    private static string[] EveryFilter(StarLibraryPageViewModel page) =>
    [
        page.SelectedLanguage,
        page.SelectedOwner,
        page.SelectedTopic,
        page.SelectedVisibility,
        page.SelectedKind,
        page.SelectedActivity,
        page.SelectedCategoryState
    ];

    private static void SetFilter(StarLibraryPageViewModel page, string field, string value)
    {
        switch (field)
        {
            case "Language": page.SelectedLanguage = value; break;
            case "Owner": page.SelectedOwner = value; break;
            case "Topic": page.SelectedTopic = value; break;
            case "Visibility": page.SelectedVisibility = value; break;
            case "Kind": page.SelectedKind = value; break;
            case "Activity": page.SelectedActivity = value; break;
            case "CategoryState": page.SelectedCategoryState = value; break;
            default: throw new ArgumentOutOfRangeException(nameof(field), field, null);
        }
    }

    private static string GetFilter(StarLibraryPageViewModel page, string field) => field switch
    {
        "Language" => page.SelectedLanguage,
        "Owner" => page.SelectedOwner,
        "Topic" => page.SelectedTopic,
        "Visibility" => page.SelectedVisibility,
        "Kind" => page.SelectedKind,
        "Activity" => page.SelectedActivity,
        "CategoryState" => page.SelectedCategoryState,
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, null)
    };
}
