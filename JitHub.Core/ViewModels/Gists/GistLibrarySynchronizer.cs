using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub.Gists;
using JitHub.Core.Services.Gists;
using JitHub.Core.Services.GitHub.Caching;

namespace JitHub.Core.ViewModels.Gists;

/// <summary>
/// Fills the Gists library: first the rows saved in the cache, or the first page when there
/// are none, then every page from GitHub in the background, dropping gists GitHub no longer lists.
/// </summary>
internal sealed class GistLibrarySynchronizer
{
    /// <summary>Gists per page, for the cache and for GitHub.</summary>
    private const int PageSize = 100;

    /// <summary>The most pages one synchronization reads, so a listing that never ends can't loop forever.</summary>
    private const int MaximumPages = 1000;

    private readonly IGitHubGistQueryService _queryService;
    private readonly GistAccountSession _session;
    private readonly GistLibrary _library;
    private readonly GistVisibleRows _rows;
    private readonly GistSynchronizationGate _synchronizationGate;
    private readonly GistBackgroundWork _work;
    private readonly GistsPageTelemetry _telemetry;
    private readonly IGistsPageProjection _page;
    private bool _hasCompleteCachedLibrary;

    public GistLibrarySynchronizer(
        IGitHubGistQueryService queryService,
        GistAccountSession session,
        GistLibrary library,
        GistVisibleRows rows,
        GistSynchronizationGate synchronizationGate,
        GistBackgroundWork work,
        GistsPageTelemetry telemetry,
        IGistsPageProjection page)
    {
        _queryService = queryService;
        _session = session;
        _library = library;
        _rows = rows;
        _synchronizationGate = synchronizationGate;
        _work = work;
        _telemetry = telemetry;
        _page = page;
    }

    /// <summary>Forgets whether the previous account's cache was complete.</summary>
    public void Reset() => _hasCompleteCachedLibrary = false;

    /// <summary>
    /// Shows the cached rows, or the first page when the cache is empty, then starts a full
    /// synchronization. A failure shows an error instead of throwing.
    /// </summary>
    public async Task LoadFirstRowsAsync(string accessToken, string userId, CancellationToken cancellationToken)
    {
        Stopwatch stopwatch = Stopwatch.StartNew();
        try
        {
            GistCachedLibrarySnapshot cachedLibrary = await _queryService.GetCachedLibraryAsync(
                accessToken,
                userId,
                PageSize,
                cancellationToken);
            _hasCompleteCachedLibrary = cachedLibrary.IsComplete;
            await _rows.MergeAndApplyAsync(cachedLibrary.Items, cancellationToken);

            if (cachedLibrary.Items.Length > 0)
            {
                _telemetry.TrackListLoaded(
                    cachedLibrary.CacheState,
                    "success",
                    _library.Count,
                    "cached_first",
                    stopwatch.Elapsed);
            }
            else
            {
                CachedResult<GitHubGist[]> firstPage = await _queryService.GetPageAsync(
                    accessToken,
                    userId,
                    1,
                    PageSize,
                    QueryFetchPolicy.StaleFirst,
                    GitHubRequestPriority.Visible,
                    cancellationToken);
                GitHubGist[] firstPageItems = firstPage.Value ?? [];
                _hasCompleteCachedLibrary = firstPageItems.Length < PageSize;
                await _rows.MergeAndApplyAsync(firstPageItems, cancellationToken);
                _telemetry.TrackListLoaded(
                    firstPage.CacheState,
                    "success",
                    _library.Count,
                    "cached_first",
                    stopwatch.Elapsed);
            }

            Start(accessToken, userId);
        }
        catch (OperationCanceledException)
        {
            // The page stopped while opening; there is nothing to report.
        }
        catch (Exception)
        {
            _page.ShowError(_page.Gists.Count == 0
                ? GistsPageText.LoadFailed
                : GistsPageText.SyncUnavailable);
            _telemetry.TrackListLoaded(
                CacheState.Error,
                "error",
                _library.Count,
                "cached_first",
                stopwatch.Elapsed);
        }
    }

    /// <summary>Starts a full synchronization, replacing one already running.</summary>
    /// <param name="followsCommittedMutation">
    /// True when it follows a change GitHub accepted, so a failure keeps the change's warning
    /// instead of showing an error.
    /// </param>
    public void Start(
        string accessToken,
        string userId,
        bool followsCommittedMutation = false,
        bool committedMutationDurabilityDegraded = false)
    {
        CancellationTokenSource source = _work.Replace(GistOperation.Synchronization);
        int generation = _synchronizationGate.Capture();
        _work.Track(
            SynchronizeAllPagesAsync(
                accessToken,
                userId,
                generation,
                followsCommittedMutation,
                committedMutationDurabilityDegraded,
                source.Token),
            source);
    }

    /// <summary>Starts a full synchronization when the page is open and signed in.</summary>
    public void Restart(bool followsCommittedMutation, bool committedMutationDurabilityDegraded)
    {
        if (_page.IsInitialized && _session.TryGet(out string accessToken, out string userId))
        {
            Start(
                accessToken,
                userId,
                followsCommittedMutation,
                committedMutationDurabilityDegraded);
        }
    }

    private async Task SynchronizeAllPagesAsync(
        string accessToken,
        string userId,
        int generation,
        bool followsCommittedMutation,
        bool committedMutationDurabilityDegraded,
        CancellationToken cancellationToken)
    {
        Stopwatch stopwatch = Stopwatch.StartNew();
        _page.IsLoadingMore = true;
        HashSet<string> listedIds = new(StringComparer.Ordinal);
        try
        {
            for (int page = 1; page <= MaximumPages; page++)
            {
                CachedResult<GitHubGist[]> result = await _queryService.GetPageAsync(
                    accessToken,
                    userId,
                    page,
                    PageSize,
                    QueryFetchPolicy.NetworkOnly,
                    GitHubRequestPriority.BackgroundRefresh,
                    cancellationToken);
                if (!_synchronizationGate.IsCurrent(generation))
                {
                    return;
                }

                GitHubGist[] pageItems = result.Value ?? [];
                foreach (GitHubGist gist in pageItems)
                {
                    listedIds.Add(gist.Id);
                }

                await _rows.MergeAndApplyAsync(pageItems, cancellationToken);
                if (pageItems.Length < PageSize)
                {
                    await FinishAsync(generation, listedIds, result.CacheState, stopwatch, cancellationToken);
                    return;
                }
            }

            if (followsCommittedMutation)
            {
                _page.ClearError();
                _page.ShowPostCommitWarning(committedMutationDurabilityDegraded, projectionFailed: true);
            }
            else
            {
                _page.ShowError(GistsPageText.SyncSafetyLimit);
            }
        }
        catch (OperationCanceledException)
        {
            // A newer synchronization, a change being saved, or stopping the page replaced it.
        }
        catch (Exception)
        {
            ReportFailure(followsCommittedMutation, committedMutationDurabilityDegraded, stopwatch);
        }
        finally
        {
            _page.IsLoadingMore = false;
        }
    }

    /// <summary>
    /// After the last page: drops gists GitHub no longer lists, clears the selection when it was
    /// one of them, and clears the messages the synchronization made out of date.
    /// </summary>
    private async Task FinishAsync(
        int generation,
        IReadOnlySet<string> listedIds,
        CacheState cacheState,
        Stopwatch stopwatch,
        CancellationToken cancellationToken)
    {
        if (!_synchronizationGate.IsCurrent(generation))
        {
            return;
        }

        string? selectedId = _page.SelectedGistItem?.StableKey;
        bool selectionRemoved = await Task.Run(
            () => _library.RemoveMissing(listedIds, selectedId),
            cancellationToken);
        if (selectionRemoved)
        {
            _page.SelectedGistItem = null;
        }

        _hasCompleteCachedLibrary = true;
        await _rows.ApplyAsync(cancellationToken: cancellationToken);
        _telemetry.TrackListLoaded(
            cacheState,
            "success",
            _library.Count,
            "reconciliation",
            stopwatch.Elapsed);
        _page.IsErrorVisible = false;
        _page.IsDurabilityWarningVisible = false;
        _page.DurabilityWarningMessage = string.Empty;
    }

    private void ReportFailure(
        bool followsCommittedMutation,
        bool committedMutationDurabilityDegraded,
        Stopwatch stopwatch)
    {
        int libraryCount = _library.Count;
        if (followsCommittedMutation)
        {
            _page.ClearError();
            _page.ShowPostCommitWarning(committedMutationDurabilityDegraded, projectionFailed: true);
        }
        else
        {
            _page.ShowError(libraryCount == 0
                ? GistsPageText.SyncFailed
                : _hasCompleteCachedLibrary
                    ? GistsPageText.OfflineComplete
                    : GistsPageText.OfflinePartial(libraryCount));
        }

        _telemetry.TrackListLoaded(
            CacheState.Error,
            "error",
            libraryCount,
            "reconciliation",
            stopwatch.Elapsed);
    }
}
