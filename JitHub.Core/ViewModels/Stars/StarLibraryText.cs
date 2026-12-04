using System.Globalization;
using JitHub.Core.Services.Localization;
using JitHub.Core.Services.Stars;

namespace JitHub.Core.ViewModels.Stars;

/// <summary>
/// The Stars page's localized text. Each value is looked up when it is read,
/// so a language change applies to the next label the page builds.
/// </summary>
internal static class StarLibraryText
{
    public static string AllLanguages => Get("Stars/Filters/AllLanguages", "All languages");
    public static string AllOwners => Get("Stars/Filters/AllOwners", "All owners");
    public static string AllTopics => Get("Stars/Filters/AllTopics", "All topics");
    public static string AllVisibility => Get("Stars/Filters/AllVisibility", "All visibility");
    public static string Public => Get("Stars/Filters/Public", "Public");
    public static string Private => Get("Stars/Filters/Private", "Private");
    public static string AllRepositories => Get("Stars/Filters/AllRepositories", "All repositories");
    public static string Sources => Get("Stars/Filters/Sources", "Sources");
    public static string Forks => Get("Stars/Filters/Forks", "Forks");
    public static string ActiveAndArchived => Get("Stars/Filters/ActiveAndArchived", "Active and archived");
    public static string Active => Get("Stars/Filters/Active", "Active");
    public static string Archived => Get("Stars/Filters/Archived", "Archived");
    public static string AnyCategory => Get("Stars/Filters/AnyCategory", "Any category");
    public static string Categorized => Get("Stars/Filters/Categorized", "Categorized");
    public static string Uncategorized => Get("Stars/Filters/Uncategorized", "Uncategorized");

    public static string AllStars => Get("Stars/SmartLists/All", "All stars");
    public static string SmartListsHeader => Get("Stars/Navigation/SmartListsHeader", "SMART LISTS");
    public static string CategoriesHeader => Get("Stars/Navigation/CategoriesHeader", "CATEGORIES");

    public static string NoStarsTitle => Get("Stars/Empty/NoStarsTitle", "No starred repositories");
    public static string NoStarsMessage => Get("Stars/Empty/NoStarsMessage", "Repositories you star on GitHub will appear here.");

    public static string AuthenticationUnavailable => Get("Stars/Status/AuthUnavailable", "GitHub authentication is unavailable.");
    public static string SyncFailedCached => Get("Stars/Status/SyncFailedCached", "Stars could not be synchronized. Showing the local library.");
    public static string LoadFailed => Get("Stars/Status/LoadFailed", "Stars could not be loaded.");
    public static string UpdateFailedCached => Get("Stars/Status/UpdateFailedCached", "Could not update Stars. Showing the local library.");
    public static string LoadFromGitHubFailed => Get("Stars/Status/LoadFromGitHubFailed", "Could not load Stars from GitHub.");
    public static string LinkCopied => Get("Stars/Status/LinkCopied", "Repository link copied.");
    public static string LinkCopyFailed => Get("Stars/Status/LinkCopyFailed", "The repository link could not be copied.");
    public static string AddedToCategory => Get("Stars/Status/AddedToCategory", "Added to category.");

    public static StarSortOption[] CreateSortOptions() =>
    [
        new(StarLibrarySort.RecentlyStarred, Get("Stars/Sort/RecentlyStarred", "Recently starred")),
        new(StarLibrarySort.RecentlyActive, Get("Stars/Sort/RecentlyActive", "Recently active")),
        new(StarLibrarySort.MostStars, Get("Stars/Sort/MostStars", "Most stars")),
        new(StarLibrarySort.Name, Get("Stars/Sort/Name", "Name")),
        new(StarLibrarySort.LeastRecentlyActive, Get("Stars/Sort/LeastRecentlyActive", "Least recently active"))
    ];

    public static string SmartListTitle(StarSmartList smartList) => smartList switch
    {
        StarSmartList.Uncategorized => Get("Stars/SmartLists/Uncategorized", "Uncategorized"),
        StarSmartList.RecentlyStarred => Get("Stars/SmartLists/RecentlyStarred", "Recently starred"),
        StarSmartList.RecentlyActive => Get("Stars/SmartLists/RecentlyActive", "Recently active"),
        StarSmartList.Archived => Get("Stars/SmartLists/Archived", "Archived"),
        _ => AllStars
    };

    public static string Count(int count, bool complete) => complete
        ? count == 1
            ? Get("Stars/Count/OneStar", "1 star")
            : LocalizedResourceText.Format("Stars/Count/StarsFormat", "{0:N0} stars", count)
        : count == 1
            ? Get("Stars/Count/OneIndexed", "1 indexed")
            : LocalizedResourceText.Format("Stars/Count/IndexedFormat", "{0:N0} indexed", count);

    public static string Selection(int count) => count == 1
        ? Get("Stars/Selection/OneSelected", "1 selected")
        : LocalizedResourceText.Format("Stars/Selection/ManySelectedFormat", "{0:N0} selected", count);

    public static string Unstarred(string fullName) =>
        FormatStrict("Stars/Status/UnstarredRepositoryFormat", "Unstarred {0}.", fullName);

    public static string BulkUnstarred(int count) =>
        FormatStrict("Stars/Status/BulkUnstarredFormat", "Unstarred {0} repositories.", count);

    public static string Restored(string fullName) =>
        FormatStrict("Stars/Status/RestoredRepositoryFormat", "Restored {0}.", fullName);

    public static string BulkAddedToCategory(int count) =>
        FormatStrict("Stars/Status/BulkAddedToCategoryFormat", "Added {0} repositories to category.", count);

    /// <summary>Picks the empty-list title and message, most specific reason first.</summary>
    public static (string Title, string Message) EmptyState(bool hasQuery, bool isCategory, bool isOffline)
    {
        if (hasQuery)
        {
            return (
                Get("Stars/Empty/NoMatchesTitle", "No matching stars"),
                Get("Stars/Empty/NoMatchesMessage", "Try a different search or clear one of the active filters."));
        }

        if (isCategory)
        {
            return (
                Get("Stars/Empty/CategoryTitle", "This category is empty"),
                Get("Stars/Empty/CategoryMessage", "Drag repositories here or use Add to category from the list."));
        }

        if (isOffline)
        {
            return (
                Get("Stars/Empty/OfflineTitle", "Stars are unavailable offline"),
                Get("Stars/Empty/OfflineMessage", "JitHub will update this library automatically when GitHub is reachable."));
        }

        return (
            NoStarsTitle,
            Get("Stars/Empty/NoStarsAutomaticMessage", "Repositories you star on GitHub will appear here automatically."));
    }

    private static string Get(string key, string fallback) =>
        LocalizedResourceText.GetString(key, fallback);

    // Status messages keep the page's original strict formatting: a broken
    // translation throws here instead of being replaced by the fallback.
    private static string FormatStrict(string key, string fallback, params object?[] arguments) =>
        string.Format(CultureInfo.CurrentCulture, Get(key, fallback), arguments);
}
