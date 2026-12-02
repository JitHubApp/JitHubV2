using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.GitHub.Transport;
using JitHub.Core.Services.Telemetry;

namespace JitHub.Core.Services.Gists;

/// <summary>
/// Keeps track of how many Gist pages are saved for each page size, and
/// whether the last one has been seen, so the saved list can be restored.
/// </summary>
internal sealed class GistCachePageIndexStore
{
    private readonly IGitHubCacheStore _cacheStore;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public GistCachePageIndexStore(IGitHubCacheStore cacheStore)
    {
        _cacheStore = cacheStore;
    }

    /// <summary>Returns the index, or null if there isn't a usable one for this page size.</summary>
    public async Task<GistCachePageIndex?> TryGetAsync(
        string partition,
        int pageSize,
        CancellationToken cancellationToken)
    {
        CachedResult<GistCachePageIndex>? cached = await _cacheStore.TryGetAsync(
            GistQueries.PageIndex(partition, pageSize),
            cancellationToken).ConfigureAwait(false);
        return cached?.Value is { PageSize: > 0, HighestKnownPage: > 0 } value && value.PageSize == pageSize
            ? value
            : null;
    }

    /// <summary>
    /// Records a page GitHub returned. A failure is reported and ignored, unless
    /// the caller cancelled.
    /// </summary>
    public async Task RecordPageAsync(
        string partition,
        int page,
        int pageSize,
        int itemCount,
        CancellationToken cancellationToken)
    {
        try
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                GitHubQuery<GistCachePageIndex> query = GistQueries.PageIndex(partition, pageSize);
                CachedResult<GistCachePageIndex>? cached = await _cacheStore.TryGetAsync(query, cancellationToken).ConfigureAwait(false);
                DateTimeOffset now = DateTimeOffset.UtcNow;
                GistCachePageIndex index = CreateIndex(cached?.Value, page, pageSize, itemCount, now);
                GitHubRestResponse<GistCachePageIndex> response = new(
                    HttpStatusCode.OK,
                    index,
                    IsNotModified: false,
                    ETag: null,
                    LastModified: null,
                    Link: null,
                    RateLimitRemaining: null,
                    RateLimitReset: null,
                    RetryAfter: null,
                    now);
                await _cacheStore.PutAsync(query, response, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                _gate.Release();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            HandledFailureReporter.Report(ex, "gists-cache-page-index");
        }
    }

    // A short page is the last one. Otherwise the list stays complete only if
    // a later page was already known to be the last.
    private static GistCachePageIndex CreateIndex(
        GistCachePageIndex? existing,
        int page,
        int pageSize,
        int itemCount,
        DateTimeOffset now)
    {
        bool isLastPage = itemCount < pageSize;
        int highestKnownPage = isLastPage
            ? page
            : Math.Max(page, existing?.HighestKnownPage ?? 0);
        bool isComplete = isLastPage ||
            (existing?.IsComplete == true && existing.HighestKnownPage > page);
        return new GistCachePageIndex
        {
            PageSize = pageSize,
            HighestKnownPage = highestKnownPage,
            IsComplete = isComplete,
            UpdatedAt = now
        };
    }
}
