using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub.Gists;
using JitHub.Core.Services.GitHub.Caching;

namespace JitHub.Core.Services.Gists;

/// <summary>
/// Restores the saved Gist list from the cache, with saved changes applied,
/// without asking GitHub.
/// </summary>
internal sealed class GistCachedLibraryReader
{
    private const int MaximumPages = 1000;
    private readonly IGitHubCacheStore _cacheStore;
    private readonly GistCachePageIndexStore _pageIndex;
    private readonly IGistMutationJournal _mutationJournal;

    public GistCachedLibraryReader(
        IGitHubCacheStore cacheStore,
        GistCachePageIndexStore pageIndex,
        IGistMutationJournal mutationJournal)
    {
        _cacheStore = cacheStore;
        _pageIndex = pageIndex;
        _mutationJournal = mutationJournal;
    }

    /// <summary>
    /// Reads every page the index knows about. Without an index, reads pages
    /// until one is missing or short.
    /// </summary>
    public async Task<GistCachedLibrarySnapshot> ReadAsync(
        string accessToken,
        string partition,
        int pageSize,
        CancellationToken cancellationToken)
    {
        GistCachePageIndex? index = await _pageIndex.TryGetAsync(
            partition,
            pageSize,
            cancellationToken).ConfigureAwait(false);
        int pageLimit = index is { HighestKnownPage: > 0 }
            ? Math.Min(index.HighestKnownPage, MaximumPages)
            : MaximumPages;
        bool fallbackScan = index is null;
        bool missingKnownPage = false;
        bool inferredComplete = false;
        int cachedPageCount = 0;
        CacheState aggregateState = CacheState.Fresh;
        Dictionary<string, GitHubGist> items = new(StringComparer.Ordinal);

        for (int page = 1; page <= pageLimit; page++)
        {
            GitHubQuery<GitHubGist[]> query = GistQueries.Page(
                accessToken,
                partition,
                page,
                pageSize,
                GitHubRequestPriority.BackgroundRefresh);
            CachedResult<GitHubGist[]>? cached = await _cacheStore.TryGetAsync(query, cancellationToken).ConfigureAwait(false);
            if (cached?.Value is not { } pageItems)
            {
                if (fallbackScan)
                {
                    break;
                }

                missingKnownPage = true;
                continue;
            }

            cachedPageCount++;
            if (cached.CacheState != CacheState.Fresh)
            {
                aggregateState = CacheState.Stale;
            }

            foreach (GitHubGist gist in pageItems)
            {
                if (!string.IsNullOrWhiteSpace(gist.Id))
                {
                    items[gist.Id] = gist;
                }
            }

            if (pageItems.Length < pageSize)
            {
                inferredComplete = true;
                if (fallbackScan)
                {
                    break;
                }
            }
        }

        bool isComplete = !missingKnownPage &&
            (index?.IsComplete == true || inferredComplete) &&
            cachedPageCount > 0;
        IReadOnlyList<GistMutationJournalEntry> mutations = await _mutationJournal.ReadAsync(
            partition,
            cancellationToken).ConfigureAwait(false);
        GitHubGist[] restoredItems = GistMutationOverlay.Apply(items.Values, mutations, includeCreates: true);
        return new GistCachedLibrarySnapshot(
            restoredItems,
            cachedPageCount,
            isComplete,
            cachedPageCount == 0 ? CacheState.Miss : aggregateState);
    }
}
