using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using JitHub.Core.Services.Stars;

namespace JitHub.Core.ViewModels.Stars;

/// <summary>
/// The Stars page's navigation lists: the smart lists, then the user's categories.
/// The page owns which item is selected; this class only builds and finds items.
/// </summary>
internal sealed class StarLibraryNavigationProjection
{
    private const string SmartGroupId = "smart";
    private const string CategoryGroupId = "categories";
    private const string CategoryGlyph = "";

    private static readonly (string Id, string Glyph, StarSmartList SmartList)[] SmartLists =
    [
        ("smart:all", "", StarSmartList.All),
        ("smart:uncategorized", "", StarSmartList.Uncategorized),
        ("smart:recently-starred", "", StarSmartList.RecentlyStarred),
        ("smart:recently-active", "", StarSmartList.RecentlyActive),
        ("smart:archived", "", StarSmartList.Archived)
    ];

    public ObservableCollection<StarNavigationItem> Items { get; } = [];

    public ObservableCollection<StarNavigationGroup> Groups { get; } = [];

    public ObservableCollection<StarCategoryViewItem> Categories { get; } = [];

    /// <summary>Replaces every list with the smart lists and the given categories.</summary>
    public void Rebuild(
        IReadOnlyList<StarCategory> categories,
        IReadOnlyDictionary<StarSmartList, int> smartListCounts)
    {
        List<StarNavigationItem> smart = SmartLists
            .Select(entry => new StarNavigationItem(
                entry.Id,
                StarLibraryText.SmartListTitle(entry.SmartList),
                entry.Glyph,
                smartListCounts.TryGetValue(entry.SmartList, out int count) ? count : 0,
                entry.SmartList,
                null))
            .ToList();
        Items.Clear();
        Groups.Clear();
        StarNavigationGroup smartGroup = new(SmartGroupId, StarLibraryText.SmartListsHeader);
        Groups.Add(smartGroup);
        foreach (StarNavigationItem item in smart)
        {
            Items.Add(item);
            smartGroup.Add(item);
        }

        Categories.Clear();
        if (categories.Count == 0)
        {
            return;
        }

        StarNavigationGroup categoryGroup = new(CategoryGroupId, StarLibraryText.CategoriesHeader);
        Groups.Add(categoryGroup);
        foreach (StarCategory category in categories)
        {
            categoryGroup.Add(AddCategoryItem(category));
        }
    }

    /// <summary>Adds one category at the end, creating the category group if needed.</summary>
    public StarNavigationItem AppendCategory(StarCategory category)
    {
        StarNavigationItem navigationItem = AddCategoryItem(category);
        StarNavigationGroup? categoryGroup = Groups.FirstOrDefault(static group => group.Id == CategoryGroupId);
        if (categoryGroup is null)
        {
            categoryGroup = new StarNavigationGroup(CategoryGroupId, StarLibraryText.CategoriesHeader);
            Groups.Add(categoryGroup);
        }

        categoryGroup.Add(navigationItem);
        return navigationItem;
    }

    public StarNavigationItem? Find(string? id) =>
        Items.FirstOrDefault(item => item.Id == id);

    public StarNavigationItem? FindCategory(string categoryId) =>
        Items.FirstOrDefault(item => string.Equals(item.Category?.Id, categoryId, StringComparison.Ordinal));

    public StarNavigationItem? FindSmartList(StarSmartList smartList) =>
        Items.FirstOrDefault(item => item.SmartList == smartList && item.Category is null);

    private StarNavigationItem AddCategoryItem(StarCategory category)
    {
        StarCategoryViewItem custom = new(category);
        Categories.Add(custom);
        StarNavigationItem navigationItem = new(
            $"category:{category.Id}",
            category.Name,
            CategoryGlyph,
            category.RepositoryCount,
            StarSmartList.All,
            custom);
        Items.Add(navigationItem);
        return navigationItem;
    }
}
