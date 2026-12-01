using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Helpers;
using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.Services.Accounts;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.Telemetry;

namespace JitHub.Core.Services.Stars;

/// <summary>
/// Updates the local star library from GitHub. Requests that arrive while a sync is
/// running for the same account share one follow-up sync.
/// </summary>
internal sealed partial class StarLibrarySynchronizer : IDisposable
{
    private static readonly TimeSpan CompleteReconciliationInterval = TimeSpan.FromHours(24);

    private readonly IStarLibraryStore _store;
    private readonly IGitHubStarQueryService _queryService;
    private readonly StarMutationOutbox _outbox;
    private readonly StarStateChangeProcessor _stateChanges;
    private readonly StarLibraryWorkGate _workGate;
    private readonly StarLibraryChangePublisher _changes;
    private readonly StarLibraryEventTelemetry _telemetry;
    private readonly ConcurrentDictionary<string, StarSyncRequestCoordinator> _coordinators = new(StringComparer.Ordinal);

    public StarLibrarySynchronizer(
        IStarLibraryStore store,
        IGitHubStarQueryService queryService,
        StarMutationOutbox outbox,
        StarStateChangeProcessor stateChanges,
        StarLibraryWorkGate workGate,
        StarLibraryChangePublisher changes,
        StarLibraryEventTelemetry telemetry)
    {
        _store = store;
        _queryService = queryService;
        _outbox = outbox;
        _stateChanges = stateChanges;
        _workGate = workGate;
        _changes = changes;
        _telemetry = telemetry;
    }

    public int CoordinatorCount => _coordinators.Count;

    public async Task<StarSyncState> SynchronizeAsync(
        string accessToken,
        string userId,
        bool forceFull,
        CancellationToken cancellationToken)
    {
        using IAccountWorkLease lease = _workGate.Enter(userId, cancellationToken);
        cancellationToken = lease.CancellationToken;
        StarSyncRequestCoordinator coordinator = _coordinators.GetOrAdd(
            userId,
            static _ => new StarSyncRequestCoordinator());
        long requestVersion = coordinator.Request(forceFull);
        await coordinator.EnterAsync(cancellationToken);
        try
        {
            StarSyncState result = await _store.GetSyncStateAsync(userId, cancellationToken);
            if (coordinator.TryTake(requestVersion, out StarSyncRequestBatch batch))
            {
                try
                {
                    await _stateChanges.TryReplayAsync(accessToken, userId, cancellationToken);
                    result = await RunAsync(
                        accessToken,
                        userId,
                        batch.ForceFull,
                        cancellationToken);
                    coordinator.Complete(batch);
                }
                catch (SynchronizationFailedException ex)
                {
                    coordinator.Abandon(batch);
                    result = ex.State;
                }
                catch
                {
                    coordinator.Abandon(batch);
                    throw;
                }
            }

            return result;
        }
        finally
        {
            coordinator.Exit();
        }
    }

    public void ClearAccountState(string partition)
    {
        if (_coordinators.TryRemove(partition, out StarSyncRequestCoordinator? coordinator))
        {
            coordinator.Dispose();
        }
    }

    public void Dispose()
    {
        foreach (string partition in _coordinators.Keys.ToArray())
        {
            ClearAccountState(partition);
        }
    }

    private async Task<StarSyncState> RunAsync(
        string accessToken,
        string userId,
        bool forceFull,
        CancellationToken cancellationToken)
    {
        Stopwatch stopwatch = Stopwatch.StartNew();
        StarSyncState previous = await _store.GetSyncStateAsync(userId, cancellationToken);
        bool fullSync = forceFull || previous.LastFullSync is null || DateTimeOffset.UtcNow - previous.LastFullSync >= CompleteReconciliationInterval;
        SyncRun run = new(userId, previous, fullSync, stopwatch);
        await _store.SaveSyncStateAsync(
            previous with { IsSyncing = true, ErrorMessage = string.Empty },
            cancellationToken);
        _changes.RaiseChanged(userId, StarLibraryChangeKind.Sync);

        try
        {
            await ReconcilePagesAsync(accessToken, run, cancellationToken);

            // Reconcile the remote page before flushing the local outbox. Pending unstars are
            // excluded from page upserts, while pending stars protect their local rows from a
            // full-sync prune until the idempotent remote mutation succeeds.
            await _outbox.FlushAsync(accessToken, userId, cancellationToken);
            return await CompleteAsync(run, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            StarSyncState failed = await SaveFailureAsync(run, ex);
            throw new SynchronizationFailedException(failed, ex);
        }
        catch (OperationCanceledException)
        {
            await SaveCancellationAsync(run);
            throw;
        }
    }

    private async Task ReconcilePagesAsync(
        string accessToken,
        SyncRun run,
        CancellationToken cancellationToken)
    {
        int page = 1;
        while (true)
        {
            GitHubRequestPriority priority = page == 1 ? GitHubRequestPriority.Visible : GitHubRequestPriority.BackgroundRefresh;
            CachedResult<GitHubStarredRepository[]> result = await _queryService.GetPageAsync(
                accessToken,
                run.UserId,
                page,
                QueryFetchPolicy.NetworkOnly,
                priority,
                cancellationToken);
            GitHubStarredRepository[] repositories = result.Value ?? [];
            await _store.UpsertPageAsync(run.UserId, repositories, run.Generation, cancellationToken);
            run.PageApplied = true;
            _changes.RaiseChanged(run.UserId, StarLibraryChangeKind.Items);

            if (!run.FullSync || repositories.Length < GitHubStarQueryService.PageSize)
            {
                break;
            }

            page++;
        }

        if (run.FullSync)
        {
            await _store.CompleteFullSyncAsync(run.UserId, run.Generation, cancellationToken);
        }
    }

    private async Task<StarSyncState> CompleteAsync(SyncRun run, CancellationToken cancellationToken)
    {
        int count = await CountStarsAsync(run.UserId, cancellationToken);
        DateTimeOffset now = DateTimeOffset.UtcNow;
        StarSyncState completed = new(
            run.UserId,
            now,
            run.FullSync ? now : run.Previous.LastFullSync,
            run.FullSync || run.Previous.IsComplete,
            false,
            count,
            string.Empty);
        await _store.SaveSyncStateAsync(completed, cancellationToken);
        _telemetry.TrackSynchronization(TelemetryTaxonomy.Results.Success, run.FullSync, run.Elapsed, count);
        _changes.RaiseChanged(run.UserId, StarLibraryChangeKind.Sync);
        return completed;
    }

    private async Task<StarSyncState> SaveFailureAsync(SyncRun run, Exception exception)
    {
        int count = await CountStarsAsync(run.UserId, CancellationToken.None);
        StarSyncState failed = run.Previous with
        {
            IsComplete = run.IsCompleteAfterInterruption,
            IsSyncing = false,
            IndexedCount = count,
            ErrorMessage = UserFacingError.For(exception, UserFacingErrorKind.Refresh, "stars-sync")
        };
        await _store.SaveSyncStateAsync(failed, CancellationToken.None);
        _telemetry.TrackSynchronization(TelemetryTaxonomy.Results.Error, run.FullSync, run.Elapsed, count);
        _changes.RaiseChanged(run.UserId, StarLibraryChangeKind.Sync);
        return failed;
    }

    private async Task SaveCancellationAsync(SyncRun run)
    {
        StarSyncState canceled = run.Previous with
        {
            IsComplete = run.IsCompleteAfterInterruption,
            IsSyncing = false
        };
        await _store.SaveSyncStateAsync(canceled, CancellationToken.None);
        _telemetry.TrackSynchronization(
            TelemetryTaxonomy.Results.Cancelled,
            run.FullSync,
            run.Elapsed,
            canceled.IndexedCount);
        _changes.RaiseChanged(run.UserId, StarLibraryChangeKind.Sync);
    }

    private async Task<int> CountStarsAsync(string userId, CancellationToken cancellationToken)
    {
        StarLibraryPage page = await _store.QueryAsync(
            new StarLibraryQuery(userId, StarSmartList.All, null, string.Empty, StarLibraryFilter.Empty, StarLibrarySort.RecentlyStarred, 0, 1),
            cancellationToken);
        return page.TotalCount;
    }

    /// <summary>
    /// One sync's progress. It never holds the access token.
    /// </summary>
    private sealed class SyncRun(string userId, StarSyncState previous, bool fullSync, Stopwatch stopwatch)
    {
        public string UserId { get; } = userId;

        public StarSyncState Previous { get; } = previous;

        public bool FullSync { get; } = fullSync;

        public string Generation { get; } = Guid.NewGuid().ToString("N");

        public TimeSpan Elapsed => stopwatch.Elapsed;

        public bool PageApplied { get; set; }

        /// <summary>
        /// Gets whether the library is still complete if this sync stops early. A full sync
        /// that has saved some pages can leave the library incomplete.
        /// </summary>
        public bool IsCompleteAfterInterruption => !(FullSync && PageApplied) && Previous.IsComplete;
    }

    private sealed class SynchronizationFailedException : Exception
    {
        public SynchronizationFailedException(StarSyncState state, Exception innerException)
            : base("Stars synchronization failed.", innerException)
        {
            State = state;
        }

        public StarSyncState State { get; }
    }
}
