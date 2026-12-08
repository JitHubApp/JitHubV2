using System;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Services.Gists;
using JitHub.Core.Services.GitHub;
using JitHub.Core.Services.GitHub.Caching;

namespace JitHub.Core.ViewModels.Gists;

/// <summary>
/// Loads the whole of a selected file that GitHub truncated: the cached copy first, then
/// GitHub's when the cache is stale. Selecting another file or gist cancels the load.
/// </summary>
internal sealed class GistFullFileLoader
{
    private readonly IGitHubGistQueryService _queryService;
    private readonly GistAccountSession _session;
    private readonly GistLibrary _library;
    private readonly GistSynchronizationGate _synchronizationGate;
    private readonly GistBackgroundWork _work;
    private readonly GistsPageTelemetry _telemetry;
    private readonly IGistsPageProjection _page;
    private int _version;

    public GistFullFileLoader(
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

    /// <summary>Cancels a running load and makes it ignore its result.</summary>
    public void Cancel()
    {
        _work.Cancel(GistOperation.FullFile);
        Invalidate();
    }

    /// <summary>Makes loads already running ignore their results.</summary>
    public void Invalidate() => Interlocked.Increment(ref _version);

    /// <summary>Loads the selected file in full, when it is truncated and the page is signed in.</summary>
    public async Task LoadAsync()
    {
        await _session.RefreshAsync(CancellationToken.None);
        if (_page.SelectedGistItem is not { } selectedGist ||
            _page.SelectedFile is not { File.Truncated: true } selectedFile ||
            string.IsNullOrWhiteSpace(selectedFile.File.RawUrl) ||
            !_session.TryGet(out _, out string userId))
        {
            return;
        }

        string gistId = selectedGist.StableKey;
        string filename = selectedFile.StableKey;
        int version = Interlocked.Increment(ref _version);
        int generation = _synchronizationGate.Capture();
        CancellationTokenSource source = _work.Replace(GistOperation.FullFile);
        _page.IsFullFileLoading = true;
        try
        {
            string partition = GitHubAccountPartition.Require(userId);
            CachedResult<string> result = await _queryService.GetRawFileAsync(
                partition,
                selectedFile.File.RawUrl!,
                QueryFetchPolicy.StaleFirst,
                GitHubRequestPriority.Visible,
                source.Token);
            if (!CanApply(version, generation, gistId, filename) || result.Value is null)
            {
                return;
            }

            Apply(gistId, filename, result.Value);
            _page.IsErrorVisible = false;

            if (result.CacheState == CacheState.Stale || result.IsRefreshInProgress)
            {
                CachedResult<string> refreshed = await _queryService.GetRawFileAsync(
                    partition,
                    selectedFile.File.RawUrl!,
                    QueryFetchPolicy.NetworkOnly,
                    GitHubRequestPriority.BackgroundRefresh,
                    source.Token);
                if (!CanApply(version, generation, gistId, filename) || refreshed.Value is null)
                {
                    return;
                }

                Apply(gistId, filename, refreshed.Value);
                _page.IsErrorVisible = false;
            }

            _telemetry.TrackAction("load_full_file", "success");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _page.ShowError(GistsPageText.FullFileFailed);
            _telemetry.TrackAction("load_full_file", "error");
        }
        finally
        {
            if (version == _version)
            {
                _page.IsFullFileLoading = false;
            }
        }
    }

    private bool CanApply(int version, int generation, string gistId, string filename) =>
        version == _version &&
        _synchronizationGate.IsCurrent(generation) &&
        string.Equals(_page.SelectedGistItem?.StableKey, gistId, StringComparison.Ordinal) &&
        string.Equals(_page.SelectedFile?.StableKey, filename, StringComparison.Ordinal);

    private void Apply(string gistId, string filename, string content)
    {
        _page.SelectedFile!.ApplyFullContent(content);
        _library.ApplyFullFileContent(gistId, filename, content);
        _page.NotifySelectedFileContentChanged();
    }
}
