using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.Me;

namespace JitHub.Core.Services.Issues;

/// <summary>
/// Gives the caller a copy of the items after each page and when loading ends.
/// Does nothing if the caller didn't ask for progress.
/// </summary>
internal sealed class IssueLoadProgress<T>
    where T : class
{
    private readonly Func<IssuePagedSection<T>, CancellationToken, Task>? _publishAsync;

    public IssueLoadProgress(Func<IssuePagedSection<T>, CancellationToken, Task>? publishAsync)
    {
        _publishAsync = publishAsync;
    }

    public Task PublishPageAsync(
        CachedResult<T[]> page,
        IReadOnlyList<T> items,
        int loadedPageCount,
        CancellationToken cancellationToken)
    {
        // Create the state even if nobody asked for progress, because that
        // reports the page's refresh error.
        IssueSectionState state = IssueSectionStates.FromResult(page) with
        {
            Completeness = PagedDataCompleteness.Loading,
            LoadedItemCount = items.Count,
            LoadedPageCount = loadedPageCount
        };
        return PublishAsync(items, state, cancellationToken);
    }

    public Task PublishResultAsync(IssuePagedSection<T> result, CancellationToken cancellationToken) =>
        PublishAsync(result.Items, result.State, cancellationToken);

    private async Task PublishAsync(
        IReadOnlyList<T> items,
        IssueSectionState state,
        CancellationToken cancellationToken)
    {
        if (_publishAsync is null)
        {
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();
        await _publishAsync(new IssuePagedSection<T>(items.ToArray(), state), cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
    }
}
