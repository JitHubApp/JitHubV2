using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Helpers;
using JitHub.Core.Models.GitHub.Issues;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.GitHub.Transport;
using JitHub.Core.Services.Me;

namespace JitHub.Core.Services.Issues;

/// <summary>
/// Loads every page of a repository's issue list. GitHub includes pull requests
/// in these pages. They count toward a full page, but not toward the list.
/// If a page fails, the list keeps what it has and is marked partial.
/// Cancellation and a rejected sign-in are passed on.
/// </summary>
internal sealed class IssueListLoader
{
    private readonly Func<int, bool, CancellationToken, Task<CachedResult<GitHubIssue[]>>> _readPageAsync;
    private readonly IssueLoadProgress<GitHubIssue> _progress;
    private readonly SortedDictionary<int, GitHubIssue[]> _pages = [];
    private IReadOnlyList<GitHubIssue> _issues = [];
    private int _loadedPages;
    private CacheState _cacheState = CacheState.Miss;
    private bool _refreshInProgress;

    private IssueListLoader(
        Func<int, bool, CancellationToken, Task<CachedResult<GitHubIssue[]>>> readPageAsync,
        IssueLoadProgress<GitHubIssue> progress)
    {
        _readPageAsync = readPageAsync;
        _progress = progress;
    }

    /// <param name="readPageAsync">Reads one page, given its number and whether to refresh it.</param>
    public static Task<IssuePagedSection<GitHubIssue>> LoadAsync(
        Func<int, bool, CancellationToken, Task<CachedResult<GitHubIssue[]>>> readPageAsync,
        Func<IssuePagedSection<GitHubIssue>, CancellationToken, Task>? progress,
        CancellationToken cancellationToken) =>
        new IssueListLoader(readPageAsync, new IssueLoadProgress<GitHubIssue>(progress))
            .LoadAsync(cancellationToken);

    private async Task<IssuePagedSection<GitHubIssue>> LoadAsync(CancellationToken cancellationToken)
    {
        PagedDataCompleteness completeness = PagedDataCompleteness.Partial;
        string? errorMessage = null;
        for (int page = 1; page <= IssuePaging.MaximumPageCount; page++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int previousIssueCount = _issues.Count;
            GitHubIssue[] rawItems;
            try
            {
                rawItems = await LoadPageAsync(page, cancellationToken);
            }
            catch (Exception ex) when (ex is not (OperationCanceledException or GitHubAuthenticationException))
            {
                errorMessage = UserFacingError.For(ex, UserFacingErrorKind.Refresh, "issue-list");
                break;
            }

            if (rawItems.Length < IssuePaging.PageSize)
            {
                completeness = PagedDataCompleteness.Complete;
                break;
            }

            if (_issues.Count == previousIssueCount && rawItems.All(static item => !item.IsPullRequest))
            {
                break;
            }

            if (page == IssuePaging.MaximumPageCount)
            {
                completeness = PagedDataCompleteness.ApiLimited;
            }
        }

        var result = new IssuePagedSection<GitHubIssue>(
            _issues.ToArray(),
            new IssueSectionState(
                _cacheState,
                _refreshInProgress,
                errorMessage,
                completeness,
                _issues.Count,
                _loadedPages));
        await _progress.PublishResultAsync(result, cancellationToken);
        return result;
    }

    /// <summary>Loads a page, then refreshes it if the saved copy might be out of date.</summary>
    /// <returns>The page's items, including pull requests.</returns>
    private async Task<GitHubIssue[]> LoadPageAsync(int page, CancellationToken cancellationToken)
    {
        CachedResult<GitHubIssue[]> result = await _readPageAsync(page, false, cancellationToken);
        await AcceptPageAsync(page, result, cancellationToken);
        if (GitHubPagedReconciler.RequiresAuthoritativeRefresh(result))
        {
            result = await _readPageAsync(page, true, cancellationToken);
            await AcceptPageAsync(page, result, cancellationToken);
        }

        return result.Value ?? [];
    }

    private Task AcceptPageAsync(
        int page,
        CachedResult<GitHubIssue[]> result,
        CancellationToken cancellationToken)
    {
        _pages[page] = result.Value ?? [];
        _issues = CombinePages(_pages);
        _loadedPages = page;
        _cacheState = result.CacheState;
        _refreshInProgress |= result.IsRefreshInProgress;
        return _progress.PublishPageAsync(result, _issues, _loadedPages, cancellationToken);
    }

    private static IReadOnlyList<GitHubIssue> CombinePages(
        IEnumerable<KeyValuePair<int, GitHubIssue[]>> pages)
    {
        List<GitHubIssue> issues = [];
        HashSet<long> keys = [];
        foreach (KeyValuePair<int, GitHubIssue[]> page in pages)
        {
            foreach (GitHubIssue issue in page.Value.Where(static item => !item.IsPullRequest))
            {
                long key = issue.Id != 0 ? issue.Id : issue.Number;
                if (keys.Add(key))
                {
                    issues.Add(issue);
                    if (issues.Count >= IssuePaging.MaximumItemCount)
                    {
                        return issues;
                    }
                }
            }
        }

        return issues;
    }
}
