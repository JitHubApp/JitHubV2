using JitHub.Core.Services.Stars;
using JitHub.Core.Tests.TestSupport;
using JitHub.Core.ViewModels.Stars;
using Xunit;

namespace JitHub.Core.Tests.ViewModels.Stars;

/// <summary>
/// Checks what a new Stars page shows, what it restores from the saved session, and
/// what it saves back as the user changes it.
/// </summary>
public sealed class StarLibraryPageViewModelSessionTests
{
    [Fact]
    public void NewPage_StartsWithEveryDefault()
    {
        using StarLibraryPageHarness harness = new();

        StarLibraryPageViewModel page = harness.Create();

        Assert.Equal(
            [
                "RecentlyStarred Recently starred",
                "RecentlyActive Recently active",
                "MostStars Most stars",
                "Name Name",
                "LeastRecentlyActive Least recently active"
            ],
            page.SortOptions.Select(static option => $"{option.Value} {option}"));
        Assert.Same(page.SortOptions[0], page.SelectedSortOption);
        Assert.Equal(string.Empty, page.SearchText);
        Assert.Equal("All languages", page.SelectedLanguage);
        Assert.Equal("All owners", page.SelectedOwner);
        Assert.Equal("All topics", page.SelectedTopic);
        Assert.Equal("All visibility", page.SelectedVisibility);
        Assert.Equal("All repositories", page.SelectedKind);
        Assert.Equal("Active and archived", page.SelectedActivity);
        Assert.Equal("Any category", page.SelectedCategoryState);
        Assert.Equal(["All languages"], page.LanguageOptions);
        Assert.Equal(["All owners"], page.OwnerOptions);
        Assert.Equal(["All topics"], page.TopicOptions);
        Assert.Equal(["All visibility", "Public", "Private"], page.VisibilityOptions);
        Assert.Equal(["All repositories", "Sources", "Forks"], page.KindOptions);
        Assert.Equal(["Active and archived", "Active", "Archived"], page.ActivityOptions);
        Assert.Equal(["Any category", "Categorized", "Uncategorized"], page.CategoryStateOptions);
        Assert.Empty(page.Repositories);
        Assert.Empty(page.NavigationItems);
        Assert.Empty(page.NavigationGroups);
        Assert.Empty(page.CustomCategories);
        Assert.Empty(page.ActiveFilterChips);
        Assert.Null(page.SelectedNavigationItem);
        Assert.Equal("All stars", page.CurrentViewTitle);
        Assert.False(page.CanEditSelectedCategory);
        Assert.False(page.HasActiveFilters);
        Assert.False(page.IsLoading);
        Assert.False(page.IsSyncing);
        Assert.True(page.IsEmpty);
        Assert.False(page.HasMore);
        Assert.False(page.HasSelection);
        Assert.Equal(0, page.SelectedCount);
        Assert.Equal("0 stars", page.ResultCountText);
        Assert.Equal(string.Empty, page.StatusText);
        Assert.Equal(string.Empty, page.SelectionText);
        Assert.Equal("No starred repositories", page.EmptyTitle);
        Assert.Equal("Repositories you star on GitHub will appear here.", page.EmptyMessage);
        Assert.Empty(harness.Library.Calls);
        Assert.Empty(harness.Tasks.Scheduled);
        Assert.Empty(harness.Telemetry.Events);
        Assert.Equal(0, harness.Library.ChangedSubscriberCount);
    }

    [Fact]
    public void NewPage_RestoresTheSavedSortSearchAndFilters()
    {
        using StarLibraryPageHarness harness = new();
        harness.Session.Sort = StarLibrarySort.MostStars;
        harness.Session.SearchText = "cli";
        harness.Session.Language = "C#";
        harness.Session.Owner = "octo";
        harness.Session.Topic = "tools";
        harness.Session.Visibility = "Private";
        harness.Session.RepositoryKind = "Forks";
        harness.Session.Activity = "Archived";
        harness.Session.CategoryState = "Uncategorized";

        StarLibraryPageViewModel page = harness.Create();

        Assert.Equal(StarLibrarySort.MostStars, page.SelectedSortOption.Value);
        Assert.Same(page.SortOptions[2], page.SelectedSortOption);
        Assert.Equal("cli", page.SearchText);
        Assert.Equal("C#", page.SelectedLanguage);
        Assert.Equal("octo", page.SelectedOwner);
        Assert.Equal("tools", page.SelectedTopic);
        Assert.Equal("Private", page.SelectedVisibility);
        Assert.Equal("Forks", page.SelectedKind);
        Assert.Equal("Archived", page.SelectedActivity);
        Assert.Equal("Uncategorized", page.SelectedCategoryState);
        Assert.Empty(page.ActiveFilterChips);
        Assert.Empty(harness.Tasks.Scheduled);
    }

    [Fact]
    public void NewPage_UnknownSavedSortFallsBackToTheFirstSort()
    {
        using StarLibraryPageHarness harness = new();
        harness.Session.Sort = (StarLibrarySort)99;

        StarLibraryPageViewModel page = harness.Create();

        Assert.Same(page.SortOptions[0], page.SelectedSortOption);
        Assert.Equal(StarLibrarySort.RecentlyStarred, harness.Session.Sort);
    }

    [Theory]
    [InlineData("Language", "", "All languages")]
    [InlineData("Language", "ALL LANGUAGES", "All languages")]
    [InlineData("Language", "rust", "rust")]
    [InlineData("Owner", " ", "All owners")]
    [InlineData("Owner", "all owners", "All owners")]
    [InlineData("Owner", "Octo", "Octo")]
    [InlineData("Topic", "", "All topics")]
    [InlineData("Topic", "All Topics", "All topics")]
    [InlineData("Topic", "cli", "cli")]
    [InlineData("Visibility", "", "All visibility")]
    [InlineData("Visibility", "public", "Public")]
    [InlineData("Visibility", "PRIVATE", "Private")]
    [InlineData("Visibility", "all visibility", "All visibility")]
    [InlineData("Visibility", "secret", "All visibility")]
    [InlineData("RepositoryKind", "", "All repositories")]
    [InlineData("RepositoryKind", "sources", "Sources")]
    [InlineData("RepositoryKind", "forks", "Forks")]
    [InlineData("RepositoryKind", "mirrors", "All repositories")]
    [InlineData("Activity", "", "Active and archived")]
    [InlineData("Activity", "active", "Active")]
    [InlineData("Activity", "ARCHIVED", "Archived")]
    [InlineData("Activity", "dormant", "Active and archived")]
    [InlineData("CategoryState", "", "Any category")]
    [InlineData("CategoryState", "categorized", "Categorized")]
    [InlineData("CategoryState", "uncategorized", "Uncategorized")]
    [InlineData("CategoryState", "tagged", "Any category")]
    public void NewPage_ReadsEachSavedFilterIntoTheShownText(string field, string saved, string shown)
    {
        using StarLibraryPageHarness harness = new();
        SetSessionValue(harness.Session, field, saved);

        StarLibraryPageViewModel page = harness.Create();

        Assert.Equal(shown, ShownValue(page, field));
    }

    [Theory]
    [InlineData("Language", "Go", "Go")]
    [InlineData("Language", null, "All languages")]
    [InlineData("Owner", "octo", "octo")]
    [InlineData("Owner", null, "All owners")]
    [InlineData("Topic", "cli", "cli")]
    [InlineData("Topic", null, "All topics")]
    [InlineData("Visibility", "Public", "Public")]
    [InlineData("Visibility", null, "All visibility")]
    [InlineData("RepositoryKind", "Sources", "Sources")]
    [InlineData("RepositoryKind", null, "All repositories")]
    [InlineData("Activity", "Active", "Active")]
    [InlineData("Activity", null, "Active and archived")]
    [InlineData("CategoryState", "Categorized", "Categorized")]
    [InlineData("CategoryState", null, "Any category")]
    public void ChangingAFilter_SavesItInTheSession(string field, string? value, string saved)
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = harness.Create();

        SetShownValue(page, field, value!);

        Assert.Equal(saved, SessionValue(harness.Session, field));
        Assert.Empty(harness.Tasks.Scheduled);
    }

    [Fact]
    public void ChangingSearchOrSort_SavesItInTheSession()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = harness.Create();

        page.SearchText = "terminal";
        page.SelectedSortOption = page.SortOptions[3];

        Assert.Equal("terminal", harness.Session.SearchText);
        Assert.Equal(StarLibrarySort.Name, harness.Session.Sort);

        page.SearchText = null!;
        page.SelectedSortOption = null!;

        Assert.Equal(string.Empty, harness.Session.SearchText);
        Assert.Equal(StarLibrarySort.Name, harness.Session.Sort);
        Assert.Empty(harness.Tasks.Scheduled);
    }

    [Fact]
    public void SetSelection_CountsAndSavesTheSelectedRepositories()
    {
        using StarLibraryPageHarness harness = new();
        StarLibraryPageViewModel page = harness.Create();
        StarRepositoryViewItem[] rows = StarLibraryData.Items(1, 2, 3).Select(StarRepositoryViewItem.FromItem).ToArray();

        page.SetSelection([rows[1]]);

        Assert.Equal(1, page.SelectedCount);
        Assert.True(page.HasSelection);
        Assert.Equal("1 selected", page.SelectionText);
        Assert.Equal([2L], harness.Session.SelectedRepositoryIds);
        Assert.Same(harness.Session.SelectedRepositoryIds, page.SelectedRepositoryIds);

        page.SetSelection(rows);

        Assert.Equal(3, page.SelectedCount);
        Assert.Equal("3 selected", page.SelectionText);
        Assert.Equal([1L, 2L, 3L], harness.Session.SelectedRepositoryIds.Order());

        page.SetSelection([]);

        Assert.Equal(0, page.SelectedCount);
        Assert.False(page.HasSelection);
        Assert.Equal("0 selected", page.SelectionText);
        Assert.Empty(harness.Session.SelectedRepositoryIds);
    }

    [Fact]
    public void SaveSelection_ReplacesTheSavedRepositories()
    {
        using StarLibraryPageHarness harness = new();
        harness.Session.SelectedRepositoryIds.Add(9);
        StarLibraryPageViewModel page = harness.Create();

        page.SaveSelection(StarLibraryData.Items(4, 4, 5).Select(StarRepositoryViewItem.FromItem));

        Assert.Equal([4L, 5L], harness.Session.SelectedRepositoryIds.Order());
        Assert.Equal(0, page.SelectedCount);
    }

    [Fact]
    public void ListScrollOffset_IsSavedAndNeverNegative()
    {
        using StarLibraryPageHarness harness = new();
        harness.Session.ScrollOffset = 12;
        StarLibraryPageViewModel page = harness.Create();

        Assert.Equal(12, page.ListScrollOffset);

        page.ListScrollOffset = 240.5;
        Assert.Equal(240.5, harness.Session.ScrollOffset);

        page.ListScrollOffset = -3;
        Assert.Equal(0, harness.Session.ScrollOffset);
        Assert.Equal(0, page.ListScrollOffset);
    }

    private static void SetSessionValue(StarLibrarySessionState session, string field, string value)
    {
        switch (field)
        {
            case "Language": session.Language = value; break;
            case "Owner": session.Owner = value; break;
            case "Topic": session.Topic = value; break;
            case "Visibility": session.Visibility = value; break;
            case "RepositoryKind": session.RepositoryKind = value; break;
            case "Activity": session.Activity = value; break;
            case "CategoryState": session.CategoryState = value; break;
            default: throw new ArgumentOutOfRangeException(nameof(field), field, null);
        }
    }

    private static string SessionValue(StarLibrarySessionState session, string field) => field switch
    {
        "Language" => session.Language,
        "Owner" => session.Owner,
        "Topic" => session.Topic,
        "Visibility" => session.Visibility,
        "RepositoryKind" => session.RepositoryKind,
        "Activity" => session.Activity,
        "CategoryState" => session.CategoryState,
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, null)
    };

    private static void SetShownValue(StarLibraryPageViewModel page, string field, string value)
    {
        switch (field)
        {
            case "Language": page.SelectedLanguage = value; break;
            case "Owner": page.SelectedOwner = value; break;
            case "Topic": page.SelectedTopic = value; break;
            case "Visibility": page.SelectedVisibility = value; break;
            case "RepositoryKind": page.SelectedKind = value; break;
            case "Activity": page.SelectedActivity = value; break;
            case "CategoryState": page.SelectedCategoryState = value; break;
            default: throw new ArgumentOutOfRangeException(nameof(field), field, null);
        }
    }

    private static string ShownValue(StarLibraryPageViewModel page, string field) => field switch
    {
        "Language" => page.SelectedLanguage,
        "Owner" => page.SelectedOwner,
        "Topic" => page.SelectedTopic,
        "Visibility" => page.SelectedVisibility,
        "RepositoryKind" => page.SelectedKind,
        "Activity" => page.SelectedActivity,
        "CategoryState" => page.SelectedCategoryState,
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, null)
    };
}
