using System.Collections.Generic;
using System.Linq;
using JitHub.Core.Helpers;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.Me;

namespace JitHub.Core.Services.PullRequests;

/// <summary>Creates and combines the states shown for pull request data.</summary>
internal static class PullRequestSectionStates
{
    private const string RefreshFailedMessage = "Refresh failed.";

    /// <summary>The state of data that couldn't be read.</summary>
    public static PullRequestSectionState Unavailable { get; } =
        new(CacheState.Miss, ErrorMessage: RefreshFailedMessage);

    /// <summary>The state added when a page of a section fails to load.</summary>
    public static PullRequestSectionState PageFailed { get; } =
        new(CacheState.Error, ErrorMessage: RefreshFailedMessage);

    /// <summary>
    /// The state of a read result. A saved refresh error becomes a message for
    /// people, and each one is reported as a handled failure.
    /// </summary>
    public static PullRequestSectionState FromResult<T>(CachedResult<T>? result)
        where T : class =>
        result is null
            ? Unavailable
            : new PullRequestSectionState(
                result.CacheState,
                result.IsRefreshInProgress,
                result.RefreshError is null
                    ? null
                    : UserFacingError.For(result.RefreshError, UserFacingErrorKind.Refresh, "pull-request-section"));

    /// <summary>
    /// Combines the state so far with the next page's. The first error wins, and
    /// otherwise the less current cache state does. Only the cache state, refresh
    /// and error are kept.
    /// </summary>
    public static PullRequestSectionState Merge(PullRequestSectionState? current, PullRequestSectionState incoming)
    {
        if (current is null)
        {
            return incoming;
        }

        string? errorMessage = current.ErrorMessage ?? incoming.ErrorMessage;
        CacheState cacheState = errorMessage is not null
            ? CacheState.Error
            : GetLessCurrentCacheState(current.CacheState, incoming.CacheState);
        return new PullRequestSectionState(
            cacheState,
            current.IsRefreshInProgress || incoming.IsRefreshInProgress,
            errorMessage);
    }

    /// <param name="combinedState">The state of the pages loaded so far, or null if none loaded.</param>
    public static PullRequestPagedSection<T> CreatePagedSection<T>(
        IReadOnlyCollection<T> items,
        PullRequestSectionState? combinedState,
        int loadedPageCount,
        PagedDataCompleteness completeness,
        int? apiLimit)
        where T : class
    {
        PullRequestSectionState state = (combinedState ?? Unavailable) with
        {
            Completeness = completeness,
            LoadedItemCount = items.Count,
            ApiLimit = apiLimit
        };
        return new PullRequestPagedSection<T>(
            items.ToArray(),
            state,
            loadedPageCount,
            completeness,
            apiLimit);
    }

    /// <summary>A complete one-page section, used for preview data.</summary>
    public static PullRequestPagedSection<T> CreateCompleteSection<T>(T[] items)
        where T : class =>
        new(
            items,
            new PullRequestSectionState(
                CacheState.Fresh,
                Completeness: PagedDataCompleteness.Complete,
                LoadedItemCount: items.Length),
            1,
            PagedDataCompleteness.Complete);

    private static CacheState GetLessCurrentCacheState(CacheState left, CacheState right)
    {
        static int Rank(CacheState state) => state switch
        {
            CacheState.Error => 5,
            CacheState.Miss => 4,
            CacheState.Stale => 3,
            CacheState.Refreshing => 2,
            _ => 1
        };

        return Rank(left) >= Rank(right) ? left : right;
    }
}
