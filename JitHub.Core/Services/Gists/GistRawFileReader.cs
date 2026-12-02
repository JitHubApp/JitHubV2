using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Services.GitHub;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.GitHub.Transport;
using JitHub.Core.Services.Lifecycle;

namespace JitHub.Core.Services.Gists;

/// <summary>
/// Reads full raw files from the cache or downloads them, and refreshes saved
/// copies in the background. Owns the background refreshes it starts.
/// </summary>
internal sealed class GistRawFileReader
{
    private static readonly TimeSpan DefaultTtl = TimeSpan.FromDays(30);
    private readonly IGitHubRequestQueue _requestQueue;
    private readonly IGitHubCacheStore _cacheStore;
    private readonly GistRawFileDownloader _downloader;
    private readonly IApplicationTaskCoordinator _taskCoordinator;
    private readonly TimeSpan _ttl;
    private readonly object _backgroundGate = new();
    private readonly HashSet<Task> _backgroundTasks = [];

    public GistRawFileReader(
        IGitHubRequestQueue requestQueue,
        IGitHubCacheStore cacheStore,
        GistRawFileDownloader downloader,
        IApplicationTaskCoordinator taskCoordinator,
        TimeSpan? ttl)
    {
        _requestQueue = requestQueue;
        _cacheStore = cacheStore;
        _downloader = downloader;
        _taskCoordinator = taskCoordinator;
        _ttl = ttl ?? DefaultTtl;
    }

    /// <summary>
    /// Returns a usable saved copy straight away, refreshing it in the
    /// background when the policy asks for that. Otherwise downloads the file.
    /// </summary>
    public async Task<CachedResult<string>> GetAsync(
        string userId,
        string rawUrl,
        QueryFetchPolicy fetchPolicy,
        GitHubRequestPriority priority,
        CancellationToken cancellationToken)
    {
        Uri source = GistRawFileSource.Normalize(rawUrl);
        string partition = GitHubAccountPartition.Require(userId);
        GitHubQuery<string> query = GistQueries.RawFile(partition, source, _ttl, priority);
        CachedResult<string>? cached = await _cacheStore.TryGetAsync(query, cancellationToken).ConfigureAwait(false);
        if (fetchPolicy != QueryFetchPolicy.NetworkOnly)
        {
            if (cached?.Value is not null)
            {
                if (fetchPolicy == QueryFetchPolicy.CacheFirst ||
                    (cached.CacheState == CacheState.Fresh && fetchPolicy != QueryFetchPolicy.RefreshInBackground))
                {
                    return cached;
                }

                StartBackgroundRefresh(query, source, cached, cancellationToken);
                return cached with { IsRefreshInProgress = true };
            }
        }

        return await RefreshAsync(query, source, cached, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Waits for the background refreshes started so far, and any they start.</summary>
    public async Task DrainBackgroundWorkAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            Task[] pending;
            lock (_backgroundGate)
            {
                pending = _backgroundTasks.Where(static task => !task.IsCompleted).ToArray();
            }

            if (pending.Length == 0)
            {
                return;
            }

            try
            {
                await Task.WhenAll(pending).WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // A cancelled refresh is finished. Draining only waits.
            }
            catch when (!cancellationToken.IsCancellationRequested)
            {
                // The task coordinator reports refresh failures. Draining only waits.
            }

            lock (_backgroundGate)
            {
                _backgroundTasks.RemoveWhere(static task => task.IsCompleted);
            }
        }
    }

    private async Task<CachedResult<string>> RefreshAsync(
        GitHubQuery<string> query,
        Uri source,
        CachedResult<string>? cached,
        CancellationToken cancellationToken)
    {
        string dedupeKey = GitHubQueryKeys.CreateDedupeKey(
            query.UserId,
            HttpMethod.Get,
            query.RelativePath,
            query.AcceptMediaType,
            query.JsonTypeInfo.Type);
        GitHubRestResponse<string> response = await _requestQueue.EnqueueForAccountAsync(
            query.UserId,
            dedupeKey,
            query.Priority,
            token => _downloader.DownloadAsync(source, cached, token),
            cancellationToken).ConfigureAwait(false);

        if (response.IsNotModified)
        {
            await _cacheStore.MarkRevalidatedAsync(query, response, cancellationToken).ConfigureAwait(false);
            CachedResult<string>? revalidated = await _cacheStore.TryGetAsync(query, cancellationToken).ConfigureAwait(false);
            return revalidated?.Value is not null
                ? revalidated with { CacheState = CacheState.Fresh }
                : throw new InvalidDataException("GitHub revalidated a Gist file that is no longer cached.");
        }

        if (response.Payload is null)
        {
            throw new InvalidDataException("GitHub returned an empty Gist file.");
        }

        await _cacheStore.PutAsync(query, response, cancellationToken).ConfigureAwait(false);
        return new CachedResult<string>(
            response.Payload,
            CacheState.Fresh,
            response.FetchedAt,
            response.FetchedAt.Add(query.Ttl),
            ETag: response.ETag,
            LastModified: response.LastModified);
    }

    private void StartBackgroundRefresh(
        GitHubQuery<string> query,
        Uri source,
        CachedResult<string> cached,
        CancellationToken cancellationToken)
    {
        GitHubQuery<string> backgroundQuery = query with { Priority = GitHubRequestPriority.BackgroundRefresh };
        Task refreshTask = _taskCoordinator.RunAsync(
            token => RefreshAsync(backgroundQuery, source, cached, token),
            new ApplicationTaskOptions("gists.raw_file.refresh", query.UserId),
            cancellationToken);
        lock (_backgroundGate)
        {
            _backgroundTasks.RemoveWhere(static task => task.IsCompleted);
            _backgroundTasks.Add(refreshTask);
        }
    }
}
