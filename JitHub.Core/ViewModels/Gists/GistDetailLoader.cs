using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub.Gists;
using JitHub.Core.Services.Gists;
using JitHub.Core.Services.GitHub.Caching;

namespace JitHub.Core.ViewModels.Gists;

/// <summary>
/// Loads the selected gist's files: the cached detail first, then GitHub's when the cache is
/// stale. A load for a gist that is no longer selected, or that a newer load replaced, is ignored.
/// </summary>
internal sealed class GistDetailLoader
{
    private readonly IGitHubGistQueryService _queryService;
    private readonly GistAccountSession _session;
    private readonly GistLibrary _library;
    private readonly GistSynchronizationGate _synchronizationGate;
    private readonly GistBackgroundWork _work;
    private readonly GistsPageTelemetry _telemetry;
    private readonly IGistsPageProjection _page;
    private int _version;

    public GistDetailLoader(
        IGitHubGistQueryService queryService,
        GistAccountSession session,
        GistLibrary library,
        GistSynchronizationGate synchronizationGate,
        GistBackgroundWork work,
        GistsPageTelemetry telemetry,
        IGistsPageProjection page)
    {
        _queryService = queryService;
        _session = session;
        _library = library;
        _synchronizationGate = synchronizationGate;
        _work = work;
        _telemetry = telemetry;
        _page = page;
    }

    /// <summary>Starts loading <paramref name="gistId"/>'s files, cancelling the previous load.</summary>
    public void Start(string gistId)
    {
        CancellationTokenSource source = _work.Replace(GistOperation.Detail);
        _work.Track(LoadAsync(gistId, source.Token), source);
    }

    /// <summary>Makes loads already running ignore their results.</summary>
    public void Invalidate() => Interlocked.Increment(ref _version);

    private async Task LoadAsync(string gistId, CancellationToken cancellationToken)
    {
        Stopwatch stopwatch = Stopwatch.StartNew();
        int version = Interlocked.Increment(ref _version);
        int generation = _synchronizationGate.Capture();
        await _session.RefreshAsync(cancellationToken);
        if (!_session.TryGet(out string accessToken, out string userId))
        {
            return;
        }

        _page.IsDetailLoading = true;
        try
        {
            CachedResult<GitHubGist> result = await _queryService.GetDetailAsync(
                accessToken,
                userId,
                gistId,
                QueryFetchPolicy.StaleFirst,
                GitHubRequestPriority.Visible,
                cancellationToken);
            if (!CanApply(version, generation, gistId) || result.Value is null)
            {
                return;
            }

            Apply(gistId, result.Value);
            _page.IsErrorVisible = false;

            if (version == _version)
            {
                _page.IsDetailLoading = false;
            }

            if (result.CacheState == CacheState.Stale || result.IsRefreshInProgress)
            {
                CachedResult<GitHubGist> refreshed = await _queryService.GetDetailAsync(
                    accessToken,
                    userId,
                    gistId,
                    QueryFetchPolicy.NetworkOnly,
                    GitHubRequestPriority.BackgroundRefresh,
                    cancellationToken);
                if (!CanApply(version, generation, gistId) || refreshed.Value is null)
                {
                    return;
                }

                Apply(gistId, refreshed.Value);
                _page.IsErrorVisible = false;
            }

            _telemetry.TrackAction("detail_selection", "success", stopwatch.Elapsed);
        }
        catch (OperationCanceledException)
        {
            // Another selection, a change being saved, or stopping the page replaced this load.
        }
        catch (Exception)
        {
            _page.ShowError(GistsPageText.DetailUnavailable);
            _telemetry.TrackAction("detail_selection", "error", stopwatch.Elapsed);
        }
        finally
        {
            if (version == _version)
            {
                _page.IsDetailLoading = false;
            }
        }
    }

    private bool CanApply(int version, int generation, string gistId) =>
        version == _version &&
        _synchronizationGate.IsCurrent(generation) &&
        string.Equals(_page.SelectedGistItem?.StableKey, gistId, StringComparison.Ordinal);

    private void Apply(string gistId, GitHubGist gist)
    {
        if (!string.Equals(gist.Id, gistId, StringComparison.Ordinal))
        {
            return;
        }

        _library.Upsert(gist);
        _page.SelectedGistItem!.ApplyGist(gist);
        _page.ApplySelectedDetail(gist);
    }
}
