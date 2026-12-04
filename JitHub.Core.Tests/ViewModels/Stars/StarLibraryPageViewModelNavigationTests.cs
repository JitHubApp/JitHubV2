using JitHub.Core.Services.Stars;
using JitHub.Core.Tests.TestSupport;
using JitHub.Core.ViewModels.Stars;
using Xunit;

namespace JitHub.Core.Tests.ViewModels.Stars;

/// <summary>
/// Checks the smart lists and categories beside the Stars list, which one is selected,
/// and creating, renaming, deleting and moving categories.
/// </summary>
public sealed class StarLibraryPageViewModelNavigationTests
{
    private const string FullQuery = "42 All category=- search='' no-filter sort=RecentlyStarred 0+100";

    private static readonly StarCategory Tools = StarLibraryData.Category("c1", "Tools", position: 0, count: 4, color: "#112233");
    private static readonly StarCategory Docs = StarLibraryData.Category("c2", "Docs", position: 1, count: 2, color: "#445566");
    private static readonly StarCategory Games = StarLibraryData.Category("c3", "Games", position: 2, count: 1234, color: "#778899");

    [Fact]
    public async Task Navigation_ListsSmartListsThenCategoriesWithTheirCounts()
    {
        using StarLibraryPageHarness harness = new();

        StarLibraryPageViewModel page = await harness.CreateHydratedAsync(Snapshot(Tools, Docs), 1);

        Assert.Equal(
            [
                "smart:all|All stars||10|10|All|-|StarsNavigation_smart_all",
                "smart:uncategorized|Uncategorized||3|3|Uncategorized|-|StarsNavigation_smart_uncategorized",
                "smart:recently-starred|Recently starred||9|9|RecentlyStarred|-|StarsNavigation_smart_recently-starred",
                "smart:recently-active|Recently active||0|0|RecentlyActive|-|StarsNavigation_smart_recently-active",
                "smart:archived|Archived||1|1|Archived|-|StarsNavigation_smart_archived",
                "category:c1|Tools||4|4|All|#112233|StarsNavigation_category_c1",
                "category:c2|Docs||2|2|All|#445566|StarsNavigation_category_c2"
            ],
            page.NavigationItems.Select(Describe));
        Assert.Equal(
            ["smart SMART LISTS 5", "categories CATEGORIES 2"],
            page.NavigationGroups.Select(static group => $"{group.Id} {group.Title} {group.Count}"));
        Assert.Equal(page.NavigationItems.Take(5), page.NavigationGroups[0]);
        Assert.Equal(page.NavigationItems.Skip(5), page.NavigationGroups[1]);
        Assert.Equal(
            ["c1 Tools #112233 0 4 #112233", "c2 Docs #445566 1 2 #445566"],
            page.CustomCategories.Select(static item => $"{item.Id} {item.Name} {item.Color} {item.Position} {item.Count} {item.AccentColor}"));
        Assert.Same(Tools, page.CustomCategories[0].Category);
        Assert.Same(page.CustomCategories[0], page.NavigationItems[5].Category);
        Assert.False(page.NavigationItems[0].IsCustomCategory);
        Assert.True(page.NavigationItems[5].IsCustomCategory);
        Assert.False(page.NavigationItems[5].IsDropTarget);
        Assert.Equal("smart:all", page.SelectedNavigationItem?.Id);
    }

    [Fact]
    public async Task Navigation_FormatsLargeCountsForTheCurrentCulture()
    {
        using StarLibraryPageHarness harness = new();

        StarLibraryPageViewModel page = await harness.CreateHydratedAsync(Snapshot(Games), 1);

        Assert.Equal(1234.ToString("N0", System.Globalization.CultureInfo.CurrentCulture), page.NavigationItems[5].CountText);
    }

    [Fact]
    public async Task Navigation_FillsFilterChoicesWithoutQueryingAgain()
    {
        using StarLibraryPageHarness harness = new();
        harness.Library.CachedPage = static (_, _) => Task.FromResult(StarLibraryData.Page(StarLibraryData.Items(1)));
        harness.Library.Snapshot = static (_, _) => Task.FromResult(StarLibraryData.Snapshot(
            languages: ["C#", "c#", "", "Go"],
            owners: ["octo", " "],
            topics: ["cli"]));
        StarLibraryPageViewModel page = harness.Create();
        await page.InitializeAsync();
        page.SelectedLanguage = "go";
        page.SelectedOwner = "ghost";
        page.SelectedTopic = "CLI";

        await harness.Tasks.RunAllAsync();

        Assert.Equal(["All languages", "C#", "Go"], page.LanguageOptions);
        Assert.Equal(["All owners", "octo"], page.OwnerOptions);
        Assert.Equal(["All topics", "cli"], page.TopicOptions);
        Assert.Equal("Go", page.SelectedLanguage);
        Assert.Equal("All owners", page.SelectedOwner);
        Assert.Equal("cli", page.SelectedTopic);
        Assert.Equal("Go", harness.Session.Language);
        Assert.Equal("All owners", harness.Session.Owner);
        Assert.Equal(
            [
                "stars.page_hydrate_and_synchronize 42",
                "stars.page_query_projection 42",
                "stars.page_query_projection 42",
                "stars.page_query_projection 42"
            ],
            harness.Tasks.Scheduled);
    }

    [Fact]
    public async Task Navigation_KeepsTheSelectedCategoryWhenTheLibraryChanges()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateHydratedAsync(Snapshot(Tools, Docs), 1);
        page.SelectedNavigationItem = page.NavigationItems.Single(static item => item.Id == "category:c2");
        await harness.Tasks.RunAllAsync();
        StarNavigationItem before = page.SelectedNavigationItem!;
        harness.ClearRecords();

        harness.Library.RaiseChanged("42", StarLibraryChangeKind.Categories);
        harness.UiThread.RunPending();
        await harness.Tasks.RunAllAsync();

        Assert.Equal("category:c2", page.SelectedNavigationItem?.Id);
        Assert.NotSame(before, page.SelectedNavigationItem);
        Assert.Equal(["stars.page_projection_refresh 42"], harness.Tasks.Scheduled);
        Assert.Equal(
            [
                "Initialize token=token user=42 query=42 All category=c2 search='' no-filter sort=RecentlyStarred 0+100",
                "Query 42 All category=c2 search='' no-filter sort=RecentlyStarred 0+100"
            ],
            harness.Library.Calls);
    }

    [Fact]
    public async Task Navigation_FallsBackToAllStarsWhenTheSelectedCategoryIsGone()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateHydratedAsync(Snapshot(Tools, Docs), 1);
        page.SelectedNavigationItem = page.NavigationItems.Single(static item => item.Id == "category:c2");
        await harness.Tasks.RunAllAsync();
        harness.Library.Snapshot = static (_, _) => Task.FromResult(StarLibraryData.Snapshot());
        harness.ClearRecords();

        harness.Library.RaiseChanged("42", StarLibraryChangeKind.Categories);
        harness.UiThread.RunPending();
        await harness.Tasks.RunAllAsync();

        Assert.Equal("smart:all", page.SelectedNavigationItem?.Id);
        Assert.Equal("smart:all", harness.Session.SelectedNavigationId);
        Assert.Single(page.NavigationGroups);
        Assert.Empty(page.CustomCategories);
        Assert.Equal(["stars.page_projection_refresh 42"], harness.Tasks.Scheduled);
    }

    [Fact]
    public async Task Navigation_RestoresASavedSmartList()
    {
        using StarLibraryPageHarness harness = new();
        harness.Session.SelectedNavigationId = "smart:archived";
        harness.Library.CachedPage = static (_, _) => Task.FromResult(StarLibraryData.Page(StarLibraryData.Items(1)));
        StarLibraryPageViewModel page = harness.Create();

        await page.InitializeAsync();
        await harness.Tasks.RunAllAsync();

        Assert.Equal("smart:archived", page.SelectedNavigationItem?.Id);
        Assert.Equal("Archived", page.CurrentViewTitle);
        Assert.StartsWith("LoadCachedPage token=token user=42 query=42 All ", harness.Library.Calls[0], StringComparison.Ordinal);
        Assert.StartsWith("Initialize token=token user=42 query=42 Archived ", harness.Library.Calls[1], StringComparison.Ordinal);
        Assert.Equal(["stars.page_hydrate_and_synchronize 42"], harness.Tasks.Scheduled);
    }

    [Fact]
    public async Task Navigation_ASavedCategoryIsReplacedByAllStarsBeforeCategoriesLoad()
    {
        using StarLibraryPageHarness harness = new();
        harness.Session.SelectedNavigationId = "category:c2";
        harness.Library.CachedPage = static (_, _) => Task.FromResult(StarLibraryData.Page(StarLibraryData.Items(1)));
        harness.Library.Snapshot = static (_, _) => Task.FromResult(Snapshot(Tools, Docs));
        StarLibraryPageViewModel page = harness.Create();

        await page.InitializeAsync();

        Assert.Equal("smart:all", page.SelectedNavigationItem?.Id);
        Assert.Equal("smart:all", harness.Session.SelectedNavigationId);

        await harness.Tasks.RunAllAsync();

        Assert.Equal("smart:all", page.SelectedNavigationItem?.Id);
    }

    [Fact]
    public async Task Selection_UpdatesTheTitleAndWhetherTheCategoryCanBeEdited()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateHydratedAsync(Snapshot(Tools), 1);
        List<string> changes = StarLibraryPageHarness.RecordChanges(page);

        page.SelectedNavigationItem = page.NavigationItems[5];

        Assert.Equal("Tools", page.CurrentViewTitle);
        Assert.True(page.CanEditSelectedCategory);
        Assert.Equal(["CurrentViewTitle", "CanEditSelectedCategory", "SelectedNavigationItem"], changes);

        page.SelectedNavigationItem = page.NavigationItems[2];

        Assert.Equal("Recently starred", page.CurrentViewTitle);
        Assert.False(page.CanEditSelectedCategory);
    }

    [Fact]
    public async Task SelectCategory_SelectsOnlyAListedCategory()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateHydratedAsync(Snapshot(Tools, Docs), 1);

        Assert.False(page.SelectCategory("missing"));
        Assert.Equal("smart:all", page.SelectedNavigationItem?.Id);
        Assert.Empty(harness.Tasks.Scheduled);

        Assert.True(page.SelectCategory("c2"));
        Assert.Equal("category:c2", page.SelectedNavigationItem?.Id);
        Assert.Equal(["stars.page_query_projection 42"], harness.Tasks.Scheduled);
    }

    [Fact]
    public async Task CreateCategory_SelectsTheNewCategoryOnceTheLibraryListsIt()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateHydratedAsync(Snapshot(Tools), 1);
        harness.Library.CreatedCategory = static (name, color) => StarLibraryData.Category("c3", name, position: 1, count: 0, color: color);
        harness.Library.Snapshot = static (_, _) => Task.FromResult(Snapshot(Tools, StarLibraryData.Category("c3", "New", position: 1, color: "#abcdef")));

        StarCategory created = await page.CreateCategoryAsync("New", "#abcdef");

        Assert.Equal("c3", created.Id);
        Assert.Equal(
            [
                "CreateCategory user=42 name=New color=#abcdef",
                $"Initialize token=token user=42 query={FullQuery}"
            ],
            harness.Library.Calls);
        Assert.Equal("category:c3", page.SelectedNavigationItem?.Id);
        Assert.Equal(["c1", "c3"], page.CustomCategories.Select(static item => item.Id));
        Assert.Equal(["stars.page_query_projection 42"], harness.Tasks.Scheduled);
    }

    [Fact]
    public async Task CreateCategory_AddsTheCategoryToTheListWhenTheLibraryDoesNotListItYet()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateHydratedAsync(Snapshot(Tools), 1);
        harness.Library.CreatedCategory = static (name, color) => StarLibraryData.Category("c9", name, position: 4, count: 7, color: color);

        await page.CreateCategoryAsync("Later", "#010203");

        StarNavigationItem added = page.NavigationItems[^1];
        Assert.Equal("category:c9|Later||7|7|All|#010203|StarsNavigation_category_c9", Describe(added));
        Assert.Same(added, page.SelectedNavigationItem);
        Assert.Equal(["c1", "c9"], page.CustomCategories.Select(static item => item.Id));
        Assert.Equal(2, page.NavigationGroups.Count);
        Assert.Same(added, page.NavigationGroups[1][^1]);
        Assert.Equal(["stars.page_query_projection 42"], harness.Tasks.Scheduled);
    }

    [Fact]
    public async Task CreateCategory_AddsTheCategoriesGroupForTheFirstCategory()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateHydratedAsync(Snapshot(), 1);
        Assert.Single(page.NavigationGroups);

        await page.CreateCategoryAsync("First", "#010203");

        Assert.Equal(
            ["smart SMART LISTS 5", "categories CATEGORIES 1"],
            page.NavigationGroups.Select(static group => $"{group.Id} {group.Title} {group.Count}"));
        Assert.Equal("category:new", page.SelectedNavigationItem?.Id);
    }

    [Fact]
    public async Task CreateCategory_FailureChangesNothing()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateHydratedAsync(Snapshot(Tools), 1);
        harness.Library.Mutation = static _ => Task.FromException(new InvalidOperationException("full"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => page.CreateCategoryAsync("New", "#abcdef"));

        Assert.Equal(["CreateCategory user=42 name=New color=#abcdef"], harness.Library.Calls);
        Assert.Equal("smart:all", page.SelectedNavigationItem?.Id);
    }

    [Fact]
    public async Task UpdateCategory_SavesThenReloadsNavigation()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateHydratedAsync(Snapshot(Tools), 1);

        await page.UpdateCategoryAsync(page.CustomCategories[0], "Renamed", "#000000");

        Assert.Equal(
            [
                "UpdateCategory user=42 id=c1 name=Renamed color=#000000",
                $"Initialize token=token user=42 query={FullQuery}"
            ],
            harness.Library.Calls);
        Assert.Empty(harness.Tasks.Scheduled);
    }

    [Fact]
    public async Task DeleteCategory_SelectsAllStarsThenReloads()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateHydratedAsync(Snapshot(Tools, Docs), 1);
        page.SelectedNavigationItem = page.NavigationItems[5];
        await harness.Tasks.RunAllAsync();
        harness.ClearRecords();

        await page.DeleteCategoryAsync(page.CustomCategories[0]);

        Assert.Equal(
            [
                "DeleteCategory user=42 id=c1",
                $"Initialize token=token user=42 query={FullQuery}",
                $"Query {FullQuery}"
            ],
            harness.Library.Calls);
        Assert.Equal("smart:all", page.SelectedNavigationItem?.Id);
        Assert.Equal(["stars.page_query_projection 42"], harness.Tasks.Scheduled);
    }

    [Theory]
    [InlineData("c2", -1, 0)]
    [InlineData("c2", 1, 2)]
    [InlineData("c1", -1, 0)]
    [InlineData("c3", 5, 2)]
    public async Task MoveCategory_KeepsTheTargetInsideTheList(string id, int delta, int target)
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateHydratedAsync(Snapshot(Tools, Docs, Games), 1);

        await page.MoveCategoryAsync(page.CustomCategories.Single(item => item.Id == id), delta);

        Assert.Equal(
            [
                $"ReorderCategory user=42 id={id} target={target}",
                $"Initialize token=token user=42 query={FullQuery}"
            ],
            harness.Library.Calls);
    }

    [Fact]
    public async Task MoveCategory_WithNoListedCategoriesMovesToTheTop()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = await harness.CreateHydratedAsync(Snapshot(), 1);

        await page.MoveCategoryAsync(new StarCategoryViewItem(StarLibraryData.Category("x", "X", position: 5)), 1);

        Assert.Equal("ReorderCategory user=42 id=x target=0", harness.Library.Calls[0]);
    }

    private static StarLibrarySnapshot Snapshot(params StarCategory[] categories) =>
        StarLibraryData.Snapshot(
            categories: categories,
            counts: new Dictionary<StarSmartList, int>
            {
                [StarSmartList.All] = 10,
                [StarSmartList.Uncategorized] = 3,
                [StarSmartList.RecentlyStarred] = 9,
                [StarSmartList.Archived] = 1
            });

    private static string Describe(StarNavigationItem item) =>
        string.Join(
            '|',
            item.Id,
            item.Title,
            item.Glyph,
            item.Count,
            item.CountText,
            item.SmartList,
            item.AccentColor.Length == 0 ? "-" : item.AccentColor,
            item.AutomationId);
}
