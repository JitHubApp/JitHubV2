using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Services.Stars;
using JitHub.Core.Services.Telemetry;
using JitHub.Core.Services.Threading;

namespace JitHub.Core.ViewModels.Stars;

/// <summary>
/// Keeps the Stars page in step with the star library: the first load, the
/// background catch-up and sync, refreshes, and changes the library reports.
/// All account work runs through the task coordinator for the page's lifetime.
/// </summary>
/// <remarks>
/// <c>partial</c> only so CsWinRT can generate its ABI projection of IDisposable.
/// </remarks>
internal sealed partial class StarLibraryPageLoader : IDisposable
{
    public const int InitialPageSize = 24;
    public const int LocalPageSize = 100;
    private static readonly TimeSpan BackgroundHydrationDelay = TimeSpan.FromMilliseconds(500);

    private readonly IGitHubStarLibraryService _library;
    private readonly StarLibraryAccountScope _account;
    private readonly StarLibraryPageWork _work;
    private readonly StarLibraryPageTelemetry _telemetry;
    private readonly IUiThreadDispatcher _uiThread;
    private readonly IStarLibraryPageProjection _page;
    private readonly SemaphoreSlim _refreshGate = new(1, 1);
    private bool _initialized;

    public StarLibraryPageLoader(
        IGitHubStarLibraryService library,
        StarLibraryAccountScope account,
        StarLibraryPageWork work,
        StarLibraryPageTelemetry telemetry,
        IUiThreadDispatcher uiThread,
        IStarLibraryPageProjection page)
    {
        _library = library;
        _account = account;
        _work = work;
        _telemetry = telemetry;
        _uiThread = uiThread;
        _page = page;
    }

    /// <summary>
    /// Shows cached rows at once, or synchronizes first when there are none, then
    /// starts listening for changes and schedules the background catch-up.
    /// A missing token or a cancellation lets a later call try again.
    /// </summary>
    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        if (_initialized)
        {
            return;
        }

        _initialized = true;
        Stopwatch loadDuration = Stopwatch.StartNew();
        if (!await _account.TryLoadAsync(cancellationToken))
        {
            _page.StatusText = StarLibraryText.AuthenticationUnavailable;
            _telemetry.TrackAuthenticationUnavailable(loadDuration.Elapsed);
            _initialized = false;
            return;
        }

        _page.IsLoading = true;
        try
        {
            StarLibraryQuery query = _page.CreateQuery(0, InitialPageSize);
            StarLibraryPage page = await _library.LoadCachedPageAsync(
                _account.AccessToken,
                _account.UserId,
                query,
                cancellationToken);
            bool hadCachedRows = page.Items.Count > 0;
            if (!hadCachedRows)
            {
                _page.IsSyncing = true;
                page = await Task.Run(
                    async () =>
                    {
                        await _library.SynchronizeAsync(
                            _account.AccessToken,
                            _account.UserId,
                            cancellationToken: cancellationToken).ConfigureAwait(false);
                        return await _library.QueryAsync(query, cancellationToken).ConfigureAwait(false);
                    },
                    cancellationToken);
            }

            _page.ApplyInitialPage(page);
            _library.Changed += Library_Changed;
            _telemetry.TrackOpened(TelemetryTaxonomy.Results.Success, hadCachedRows, loadDuration.Elapsed);
            _work.Run(
                "stars.page_hydrate_and_synchronize",
                _account.UserId,
                token => HydrateAndSynchronizeAsync(hadCachedRows, token));
        }
        catch (OperationCanceledException)
        {
            _telemetry.TrackOpened(TelemetryTaxonomy.Results.Cancelled, _page.RowCount > 0, loadDuration.Elapsed);
            _library.Changed -= Library_Changed;
            _initialized = false;
        }
        catch (Exception)
        {
            // The page stays open: it keeps any rows it has and says the load failed.
            _page.StatusText = _page.RowCount > 0 ? StarLibraryText.SyncFailedCached : StarLibraryText.LoadFailed;
            _telemetry.TrackOpened(TelemetryTaxonomy.Results.Error, _page.RowCount > 0, loadDuration.Elapsed);
        }
        finally
        {
            _page.IsLoading = false;
            if (!_initialized)
            {
                _page.IsSyncing = false;
            }
        }
    }

    /// <summary>
    /// Queries the rows again. Returns false without querying before the first load,
    /// or while another refresh is running.
    /// </summary>
    public async Task<bool> RefreshRowsAsync(CancellationToken cancellationToken = default)
    {
        if (!_initialized || !await _refreshGate.WaitAsync(0, cancellationToken))
        {
            return false;
        }

        try
        {
            int limit = Math.Max(LocalPageSize, _page.RowCount);
            StarLibraryPage page = await _library.QueryAsync(_page.CreateQuery(0, limit), cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            _page.ApplyPage(page);
            return true;
        }
        finally
        {
            _refreshGate.Release();
        }
    }

    /// <summary>Reloads the categories, counts and filter options.</summary>
    public async Task RefreshNavigationAsync(CancellationToken cancellationToken = default)
    {
        await _account.RefreshAsync(cancellationToken);
        StarLibrarySnapshot snapshot = await _library.InitializeAsync(
            _account.AccessToken,
            _account.UserId,
            _page.CreateQuery(0, Math.Max(LocalPageSize, _page.RowCount)),
            cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        _page.ApplyNavigation(snapshot);
    }

    /// <summary>
    /// Runs work for the current account once the page has loaded. Does nothing
    /// after the page closed, before it loaded, or without a known account.
    /// </summary>
    public void ScheduleAccountTask(string taskName, Func<CancellationToken, Task> operation)
    {
        if (_work.IsClosed || !_initialized || !_account.CanRunAccountWork)
        {
            return;
        }

        _work.Run(taskName, _account.UserId, operation);
    }

    public void Dispose()
    {
        _library.Changed -= Library_Changed;
    }

    private async Task HydrateAndSynchronizeAsync(bool synchronize, CancellationToken cancellationToken)
    {
        await Task.Delay(BackgroundHydrationDelay, cancellationToken);
        await RefreshNavigationAsync(cancellationToken);
        if (synchronize)
        {
            await SynchronizeAsync(cancellationToken);
        }
        else
        {
            _page.IsSyncing = false;
        }
    }

    private async Task SynchronizeAsync(CancellationToken cancellationToken)
    {
        _page.IsSyncing = true;
        try
        {
            await _account.RefreshAsync(cancellationToken);
            StarSyncState state = await _library.SynchronizeAsync(
                _account.AccessToken,
                _account.UserId,
                cancellationToken: cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            _page.StatusText = string.IsNullOrWhiteSpace(state.ErrorMessage)
                ? string.Empty
                : _page.RowCount > 0
                    ? StarLibraryText.UpdateFailedCached
                    : StarLibraryText.LoadFromGitHubFailed;
            await RefreshNavigationAsync(cancellationToken);
            await RefreshRowsAsync(cancellationToken);
        }
        finally
        {
            _page.IsSyncing = false;
        }
    }

    private void Library_Changed(object? sender, StarLibraryChangedEventArgs e)
    {
        if (!_account.Owns(e.UserId))
        {
            return;
        }

        _uiThread.TryEnqueue(() => OnLibraryChanged(e.Kind));
    }

    private void OnLibraryChanged(StarLibraryChangeKind kind)
    {
        if (kind == StarLibraryChangeKind.Sync)
        {
            ScheduleProjectionRefresh(StarProjectionRefresh.SyncStatus);
        }
        else if (kind == StarLibraryChangeKind.Degraded)
        {
            StarLibraryDegradedState state = _library.GetDegradedState(_account.UserId);
            _page.StatusText = state.IsDegraded ? state.Message : string.Empty;
        }
        else if (kind is StarLibraryChangeKind.Items or StarLibraryChangeKind.Categories)
        {
            StarProjectionRefresh refresh = StarProjectionRefresh.Repositories;
            if (kind == StarLibraryChangeKind.Categories)
            {
                refresh |= StarProjectionRefresh.Navigation;
            }

            ScheduleProjectionRefresh(refresh);
        }
    }

    private void ScheduleProjectionRefresh(StarProjectionRefresh refresh)
    {
        ScheduleAccountTask(
            "stars.page_projection_refresh",
            async cancellationToken =>
            {
                if ((refresh & StarProjectionRefresh.SyncStatus) != 0)
                {
                    await UpdateSyncStatusAsync(cancellationToken);
                }

                if ((refresh & StarProjectionRefresh.Navigation) != 0)
                {
                    await RefreshNavigationAsync(cancellationToken);
                }

                if ((refresh & StarProjectionRefresh.Repositories) != 0)
                {
                    await RefreshRowsAsync(cancellationToken);
                }
            });
    }

    private async Task UpdateSyncStatusAsync(CancellationToken cancellationToken)
    {
        StarLibraryPage page = await _library.QueryAsync(_page.CreateQuery(0, 1), cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        _page.ApplySyncStatus(page);
    }
}
