using System;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.Me;

namespace JitHub.Core.Services.PullRequests;

/// <summary>
/// Loads every page of a pull request section, list or piece of repository
/// metadata. A page that fails ends the section with what loaded before it;
/// only cancellation is passed on.
/// </summary>
internal static class PullRequestSectionLoader
{
    /// <param name="getPageAsync">Reads a page, starting at 1.</param>
    /// <param name="refreshPageAsync">
    /// Gets a page from GitHub when the page that was read is out of date or
    /// still refreshing, or null to keep every page as it was read.
    /// </param>
    /// <param name="keySelector">Tells items apart. Items with a blank key are always kept.</param>
    /// <param name="apiLimit">The most items to load, or null for no limit.</param>
    /// <param name="progress">Called after each page that loads, and with the result.</param>
    public static async Task<PullRequestPagedSection<T>> LoadAsync<T>(
        Func<int, CancellationToken, Task<CachedResult<T[]>>> getPageAsync,
        Func<int, CancellationToken, Task<CachedResult<T[]>>>? refreshPageAsync,
        Func<T, string> keySelector,
        int? apiLimit,
        Action<PullRequestPagedSection<T>>? progress,
        CancellationToken cancellationToken)
        where T : class
    {
        PullRequestSectionItems<T> items = new(keySelector, apiLimit);
        PullRequestSectionState? combinedState = null;
        int loadedPageCount = 0;
        PagedDataCompleteness completeness = PagedDataCompleteness.Partial;

        for (int pageNumber = 1; ; pageNumber++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CachedResult<T[]> page;
            try
            {
                page = await getPageAsync(pageNumber, cancellationToken);
                if (refreshPageAsync is not null && GitHubPagedReconciler.RequiresAuthoritativeRefresh(page))
                {
                    page = await refreshPageAsync(pageNumber, cancellationToken);
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                // The section keeps the pages that loaded and shows "Refresh failed."
                // instead. This includes a rejected sign-in and a missing account.
                combinedState = PullRequestSectionStates.Merge(combinedState, PullRequestSectionStates.PageFailed);
                break;
            }

            loadedPageCount = pageNumber;
            combinedState = PullRequestSectionStates.Merge(combinedState, PullRequestSectionStates.FromResult(page));
            T[] pageItems = page.Value ?? [];
            bool addedItems = items.AddPage(pageItems);
            PagedDataCompleteness pageCompleteness = items.IsApiLimited
                ? PagedDataCompleteness.ApiLimited
                : pageItems.Length < PullRequestPaging.PageSize
                    ? PagedDataCompleteness.Complete
                    : !addedItems
                        ? PagedDataCompleteness.Partial
                        : PagedDataCompleteness.Loading;
            progress?.Invoke(PullRequestSectionStates.CreatePagedSection(
                items.Items,
                combinedState,
                loadedPageCount,
                pageCompleteness,
                apiLimit));

            if (pageCompleteness != PagedDataCompleteness.Loading)
            {
                completeness = pageCompleteness;
                break;
            }
        }

        PagedDataCompleteness finalCompleteness = combinedState?.ErrorMessage is not null
            ? PagedDataCompleteness.Partial
            : completeness;
        PullRequestPagedSection<T> finalResult = PullRequestSectionStates.CreatePagedSection(
            items.Items,
            combinedState,
            loadedPageCount,
            finalCompleteness,
            apiLimit);
        progress?.Invoke(finalResult);
        return finalResult;
    }

    /// <summary>
    /// Loads every page, reading saved pages first. Pages after the first are
    /// read at background priority, and out-of-date pages are refreshed in the
    /// background.
    /// </summary>
    /// <param name="createRequest">Creates the request for a page at a priority.</param>
    public static Task<PullRequestPagedSection<T>> LoadSavedFirstAsync<T>(
        PullRequestRequestReader reader,
        string accessToken,
        string userId,
        Func<int, GitHubRequestPriority, PullRequestRequest<T[]>> createRequest,
        Func<T, string> keySelector,
        int? apiLimit,
        CancellationToken cancellationToken)
        where T : class =>
        LoadAsync(
            (page, token) => reader.ReadAsync(
                accessToken,
                userId,
                createRequest(page, page == 1 ? GitHubRequestPriority.Visible : GitHubRequestPriority.BackgroundRefresh),
                QueryFetchPolicy.StaleFirst,
                token),
            (page, token) => reader.ReadAsync(
                accessToken,
                userId,
                createRequest(page, GitHubRequestPriority.BackgroundRefresh),
                QueryFetchPolicy.NetworkOnly,
                token),
            keySelector,
            apiLimit,
            progress: null,
            cancellationToken);
}
