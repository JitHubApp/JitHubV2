using JitHub.Core.Services.Stars;

namespace JitHub.Core.ViewModels.Stars;

/// <summary>
/// The Stars page as <see cref="StarLibraryPageLoader"/> sees it: the query its
/// current choices make, and the state the loader shows on it.
/// </summary>
internal interface IStarLibraryPageProjection
{
    bool IsLoading { get; set; }

    bool IsSyncing { get; set; }

    string StatusText { get; set; }

    int RowCount { get; }

    StarLibraryQuery CreateQuery(int offset, int limit);

    /// <summary>Shows the first page with only the smart lists, before categories load.</summary>
    void ApplyInitialPage(StarLibraryPage page);

    /// <summary>Replaces the rows, keeping rows that are still present.</summary>
    void ApplyPage(StarLibraryPage page);

    /// <summary>Replaces the navigation and filter options without starting a query.</summary>
    void ApplyNavigation(StarLibrarySnapshot snapshot);

    /// <summary>Updates only the sync state and the count.</summary>
    void ApplySyncStatus(StarLibraryPage page);
}
