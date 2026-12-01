using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Helpers;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.GitHub.Transport;
using JitHub.Core.Services.Me;

namespace JitHub.Core.Services.Issues;

/// <summary>
/// Loads every page of one section, such as comments, reactions or labels. If a
/// page fails, the section keeps what it has and is marked partial. Cancellation
/// and a rejected sign-in are passed on.
/// </summary>
internal sealed class IssueSectionLoader<T>
    where T : class
{
    private readonly Func<int, bool, CancellationToken, Task<CachedResult<T[]>>> _readPageAsync;
    private readonly Func<T, string> _keySelector;
    private readonly IssueLoadProgress<T> _progress;
    private readonly SortedDictionary<int, T[]> _pages = [];
    private IReadOnlyList<T> _items = [];
    private int _loadedPages;

    // Completeness and the counts are added when loading ends.
    private IssueSectionState _state = new(CacheState.Miss, ErrorMessage: "No issue data is available.");

    private IssueSectionLoader(
        Func<int, bool, CancellationToken, Task<CachedResult<T[]>>> readPageAsync,
        Func<T, string> keySelector,
        IssueLoadProgress<T> progress)
    {
        _readPageAsync = readPageAsync;
        _keySelector = keySelector;
        _progress = progress;
    }

    /// <param name="readPageAsync">Reads one page, given its number and whether to refresh it.</param>
    /// <param name="keySelector">Identifies duplicates. Items with a blank key are left out.</param>
    public static Task<IssuePagedSection<T>> LoadAsync(
        Func<int, bool, CancellationToken, Task<CachedResult<T[]>>> readPageAsync,
        Func<T, string> keySelector,
        Func<IssuePagedSection<T>, CancellationToken, Task>? progress,
        CancellationToken cancellationToken) =>
        new IssueSectionLoader<T>(readPageAsync, keySelector, new IssueLoadProgress<T>(progress))
            .LoadAsync(cancellationToken);

    private async Task<IssuePagedSection<T>> LoadAsync(CancellationToken cancellationToken)
    {
        PagedDataCompleteness completeness = PagedDataCompleteness.Partial;
        for (int page = 1; page <= IssuePaging.MaximumPageCount; page++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int countBeforePage = _items.Count;
            CachedResult<T[]>? result = await TryLoadPageAsync(page, cancellationToken);
            if (result is null)
            {
                break;
            }

            int pageItemCount = result.Value?.Length ?? 0;
            _state = IssueSectionStates.FromResult(result);
            if (pageItemCount < IssuePaging.PageSize)
            {
                completeness = PagedDataCompleteness.Complete;
                break;
            }

            if (_items.Count == countBeforePage)
            {
                break;
            }

            if (_items.Count >= IssuePaging.MaximumItemCount)
            {
                completeness = PagedDataCompleteness.ApiLimited;
                break;
            }
        }

        var section = new IssuePagedSection<T>(
            _items.ToArray(),
            _state with
            {
                Completeness = completeness,
                LoadedItemCount = _items.Count,
                LoadedPageCount = _loadedPages
            });
        await _progress.PublishResultAsync(section, cancellationToken);
        return section;
    }

    /// <summary>Loads a page, then refreshes it if the saved copy might be out of date.</summary>
    /// <returns>The page, or null if it failed. After a failure, the state has the error.</returns>
    private async Task<CachedResult<T[]>?> TryLoadPageAsync(int page, CancellationToken cancellationToken)
    {
        CachedResult<T[]> result;
        try
        {
            result = await _readPageAsync(page, false, cancellationToken);
            await AcceptPageAsync(page, result, cancellationToken);
        }
        catch (Exception ex) when (CanContinueAfter(ex))
        {
            _state = new IssueSectionState(
                CacheState.Error,
                ErrorMessage: UserFacingError.For(
                    ex,
                    _items.Count > 0 ? UserFacingErrorKind.Refresh : UserFacingErrorKind.Loading,
                    "issue-section"));
            return null;
        }

        if (!GitHubPagedReconciler.RequiresAuthoritativeRefresh(result))
        {
            return result;
        }

        try
        {
            result = await _readPageAsync(page, true, cancellationToken);
            await AcceptPageAsync(page, result, cancellationToken);
            return result;
        }
        catch (Exception ex) when (CanContinueAfter(ex))
        {
            // Unlike a failed first read, this keeps the state of the page that was read.
            _state = IssueSectionStates.FromResult(result) with
            {
                ErrorMessage = UserFacingError.For(ex, UserFacingErrorKind.Refresh, "issue-section")
            };
            return null;
        }
    }

    private Task AcceptPageAsync(int page, CachedResult<T[]> result, CancellationToken cancellationToken)
    {
        _pages[page] = result.Value ?? [];
        _items = CombinePages(_pages, _keySelector);
        _loadedPages = page;
        return _progress.PublishPageAsync(result, _items, _loadedPages, cancellationToken);
    }

    private static bool CanContinueAfter(Exception exception) =>
        exception is not (OperationCanceledException or GitHubAuthenticationException);

    private static IReadOnlyList<T> CombinePages(
        IEnumerable<KeyValuePair<int, T[]>> pages,
        Func<T, string> keySelector)
    {
        List<T> items = [];
        HashSet<string> keys = new(StringComparer.Ordinal);
        foreach (KeyValuePair<int, T[]> page in pages)
        {
            foreach (T item in page.Value)
            {
                string key = keySelector(item);
                if (!string.IsNullOrWhiteSpace(key) && keys.Add(key))
                {
                    items.Add(item);
                    if (items.Count >= IssuePaging.MaximumItemCount)
                    {
                        return items;
                    }
                }
            }
        }

        return items;
    }
}
