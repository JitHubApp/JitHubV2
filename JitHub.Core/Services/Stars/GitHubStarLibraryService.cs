using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.Services.Accounts;
using JitHub.Core.Services.GitHub;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.Lifecycle;
using JitHub.Core.Services.Repositories;
using JitHub.Core.Services.Telemetry;

namespace JitHub.Core.Services.Stars;

/// <summary>
/// The app's entry point to the star library. It reads the local library and manages
/// categories. Separate classes handle syncing, changes waiting to be sent, and changes
/// made elsewhere in the app.
/// </summary>
public sealed partial class GitHubStarLibraryService : IGitHubStarLibraryService, IDisposable
{
    private readonly IStarLibraryStore _store;
    private readonly IStarLibraryRecoveryStore _recoveryStore;
    private readonly IApplicationTaskCoordinator _taskCoordinator;
    private readonly StarLibraryWorkGate _workGate;
    private readonly StarLibraryChangePublisher _changes;
    private readonly StarLibraryEventTelemetry _telemetry;
    private readonly StarMutationOutbox _outbox;
    private readonly StarStateChangeProcessor _stateChanges;
    private readonly StarLibrarySynchronizer _synchronizer;

    public GitHubStarLibraryService(
        IStarLibraryStore store,
        IGitHubStarQueryService queryService,
        IGitHubClientService clientService,
        IGitHubQueryService cacheQueryService,
        IStarLibraryRecoveryStore recoveryStore,
        ITelemetryService telemetry,
        IAccountWorkQuiescence accountWork,
        IApplicationTaskCoordinator taskCoordinator)
        : this(
            store,
            queryService,
            new GitHubRepositoryQueryService(cacheQueryService),
            clientService,
            cacheQueryService,
            recoveryStore,
            telemetry,
            accountWork,
            taskCoordinator)
    {
    }

    public GitHubStarLibraryService(
        IStarLibraryStore store,
        IGitHubStarQueryService queryService,
        IGitHubRepositoryQueryService repositoryQueryService,
        IGitHubClientService clientService,
        IGitHubQueryService cacheQueryService,
        ITelemetryService telemetry)
        : this(
            store,
            queryService,
            repositoryQueryService,
            clientService,
            cacheQueryService,
            new StarLibraryRecoveryStore(
                System.IO.Path.Combine(
                    System.IO.Path.GetDirectoryName(store.DatabasePath) ?? AppContext.BaseDirectory,
                    "repository-action-recovery.json")),
            telemetry,
            new AccountWorkQuiescence(),
            new ApplicationTaskCoordinator())
    {
    }

    public GitHubStarLibraryService(
        IStarLibraryStore store,
        IGitHubStarQueryService queryService,
        IGitHubClientService clientService,
        IGitHubQueryService cacheQueryService,
        ITelemetryService telemetry)
        : this(
            store,
            queryService,
            new GitHubRepositoryQueryService(cacheQueryService),
            clientService,
            cacheQueryService,
            new StarLibraryRecoveryStore(
                System.IO.Path.Combine(
                    System.IO.Path.GetDirectoryName(store.DatabasePath) ?? AppContext.BaseDirectory,
                    "repository-action-recovery.json")),
            telemetry,
            new AccountWorkQuiescence(),
            new ApplicationTaskCoordinator())
    {
    }

    public GitHubStarLibraryService(
        IStarLibraryStore store,
        IGitHubStarQueryService queryService,
        IGitHubClientService clientService,
        IGitHubQueryService cacheQueryService,
        IStarLibraryRecoveryStore recoveryStore,
        ITelemetryService telemetry)
        : this(
            store,
            queryService,
            new GitHubRepositoryQueryService(cacheQueryService),
            clientService,
            cacheQueryService,
            recoveryStore,
            telemetry,
            new AccountWorkQuiescence(),
            new ApplicationTaskCoordinator())
    {
    }

    public GitHubStarLibraryService(
        IStarLibraryStore store,
        IGitHubStarQueryService queryService,
        IGitHubClientService clientService,
        IGitHubQueryService cacheQueryService,
        IStarLibraryRecoveryStore recoveryStore,
        ITelemetryService telemetry,
        IAccountWorkQuiescence accountWork)
        : this(
            store,
            queryService,
            new GitHubRepositoryQueryService(cacheQueryService),
            clientService,
            cacheQueryService,
            recoveryStore,
            telemetry,
            accountWork,
            new ApplicationTaskCoordinator())
    {
    }

    public GitHubStarLibraryService(
        IStarLibraryStore store,
        IGitHubStarQueryService queryService,
        IGitHubRepositoryQueryService repositoryQueryService,
        IGitHubClientService clientService,
        IGitHubQueryService cacheQueryService,
        IStarLibraryRecoveryStore recoveryStore,
        ITelemetryService telemetry,
        IAccountWorkQuiescence accountWork,
        IApplicationTaskCoordinator taskCoordinator)
    {
        _store = store;
        _recoveryStore = recoveryStore;
        _taskCoordinator = taskCoordinator;
        _workGate = new StarLibraryWorkGate(accountWork);
        _changes = new StarLibraryChangePublisher(cacheQueryService, args => Changed?.Invoke(this, args));
        _telemetry = new StarLibraryEventTelemetry(telemetry);
        _outbox = new StarMutationOutbox(
            store,
            clientService,
            _workGate,
            _changes,
            _telemetry,
            taskCoordinator);
        _stateChanges = new StarStateChangeProcessor(
            store,
            recoveryStore,
            repositoryQueryService,
            _workGate,
            _changes,
            _telemetry,
            taskCoordinator,
            ScheduleSynchronization);
        _synchronizer = new StarLibrarySynchronizer(
            store,
            queryService,
            _outbox,
            _stateChanges,
            _workGate,
            _changes,
            _telemetry);
    }

    public event EventHandler<StarLibraryChangedEventArgs>? Changed;

    /// <summary>
    /// Number of accounts that own a sync request coordinator. Clearing an
    /// account's state or disposing the service removes its coordinator.
    /// </summary>
    internal int SyncCoordinatorCount => _synchronizer.CoordinatorCount;

    public StarLibraryDegradedState GetDegradedState(string userId) =>
        _stateChanges.GetDegradedState(userId);

    public Task ClearAccountStateAsync(string userId, CancellationToken cancellationToken = default)
    {
        string partition = GitHubAccountPartition.Require(userId, nameof(userId));
        cancellationToken.ThrowIfCancellationRequested();

        _synchronizer.ClearAccountState(partition);
        _outbox.ClearAccountState(partition);
        _stateChanges.ClearAccountState(partition);
        return Task.CompletedTask;
    }

    public async Task<StarLibraryPage> LoadCachedPageAsync(
        string accessToken,
        string userId,
        StarLibraryQuery query,
        CancellationToken cancellationToken = default)
    {
        using IAccountWorkLease lease = _workGate.Enter(userId, cancellationToken);
        return await LoadCachedPageCoreAsync(accessToken, userId, query, lease.CancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<StarLibrarySnapshot> InitializeAsync(
        string accessToken,
        string userId,
        StarLibraryQuery query,
        CancellationToken cancellationToken = default)
    {
        using IAccountWorkLease lease = _workGate.Enter(userId, cancellationToken);
        CancellationToken operationToken = lease.CancellationToken;
        StarLibraryPage page = await LoadCachedPageCoreAsync(
            accessToken,
            userId,
            query,
            operationToken).ConfigureAwait(false);
        Task<IReadOnlyList<StarCategory>> categoriesTask = _store.GetCategoriesAsync(userId, operationToken);
        Task<IReadOnlyList<string>> languagesTask = _store.GetFacetValuesAsync(userId, "languages", operationToken);
        Task<IReadOnlyList<string>> ownersTask = _store.GetFacetValuesAsync(userId, "owners", operationToken);
        Task<IReadOnlyList<string>> topicsTask = _store.GetFacetValuesAsync(userId, "topics", operationToken);
        Task<IReadOnlyDictionary<StarSmartList, int>> smartListCountsTask = _store.GetSmartListCountsAsync(userId, operationToken);
        await Task.WhenAll(categoriesTask, languagesTask, ownersTask, topicsTask, smartListCountsTask);
        IReadOnlyList<StarCategory> categories = await categoriesTask;
        IReadOnlyList<string> languages = await languagesTask;
        IReadOnlyList<string> owners = await ownersTask;
        IReadOnlyList<string> topics = await topicsTask;
        IReadOnlyDictionary<StarSmartList, int> smartListCounts = await smartListCountsTask;
        return new StarLibrarySnapshot(
            page,
            categories,
            languages,
            owners,
            topics,
            smartListCounts);
    }

    private async Task<StarLibraryPage> LoadCachedPageCoreAsync(
        string accessToken,
        string userId,
        StarLibraryQuery query,
        CancellationToken operationToken)
    {
        await _store.InitializeAsync(operationToken);
        await StarLibraryClearCoordinator.RecoverAsync(_store, _recoveryStore, operationToken)
            .ConfigureAwait(false);
        await _stateChanges.TryReplayAsync(accessToken, userId, operationToken);
        return await _store.QueryAsync(query, operationToken).ConfigureAwait(false);
    }

    public async Task<StarLibraryPage> QueryAsync(StarLibraryQuery query, CancellationToken cancellationToken = default)
    {
        using IAccountWorkLease lease = _workGate.Enter(query.UserId, cancellationToken);
        return await _store.QueryAsync(query, lease.CancellationToken).ConfigureAwait(false);
    }

    public Task<StarSyncState> SynchronizeAsync(
        string accessToken,
        string userId,
        bool forceFull = false,
        CancellationToken cancellationToken = default) =>
        _synchronizer.SynchronizeAsync(accessToken, userId, forceFull, cancellationToken);

    public async Task<StarCategory> CreateCategoryAsync(string userId, string name, string color, CancellationToken cancellationToken = default)
    {
        using IAccountWorkLease lease = _workGate.Enter(userId, cancellationToken);
        StarCategory category = await _store.CreateCategoryAsync(userId, name, color, lease.CancellationToken);
        _telemetry.TrackCategory("stars.category.created", TelemetryTaxonomy.Actions.Create);
        _changes.RaiseChanged(userId, StarLibraryChangeKind.Categories);
        return category;
    }

    public async Task<StarCategory> UpdateCategoryAsync(string userId, string categoryId, string name, string color, CancellationToken cancellationToken = default)
    {
        using IAccountWorkLease lease = _workGate.Enter(userId, cancellationToken);
        StarCategory category = await _store.UpdateCategoryAsync(userId, categoryId, name, color, lease.CancellationToken);
        _telemetry.TrackCategory("stars.category.updated", TelemetryTaxonomy.Actions.Update);
        _changes.RaiseChanged(userId, StarLibraryChangeKind.Categories);
        return category;
    }

    public async Task DeleteCategoryAsync(string userId, string categoryId, CancellationToken cancellationToken = default)
    {
        using IAccountWorkLease lease = _workGate.Enter(userId, cancellationToken);
        await _store.DeleteCategoryAsync(userId, categoryId, lease.CancellationToken);
        _telemetry.TrackCategory("stars.category.deleted", TelemetryTaxonomy.Actions.Delete);
        _changes.RaiseChanged(userId, StarLibraryChangeKind.Categories);
        _changes.RaiseChanged(userId, StarLibraryChangeKind.Items);
    }

    public async Task ReorderCategoryAsync(string userId, string categoryId, int targetPosition, CancellationToken cancellationToken = default)
    {
        using IAccountWorkLease lease = _workGate.Enter(userId, cancellationToken);
        await _store.ReorderCategoryAsync(userId, categoryId, targetPosition, lease.CancellationToken);
        _telemetry.TrackCategory("stars.category.updated", TelemetryTaxonomy.Actions.Reorder);
        _changes.RaiseChanged(userId, StarLibraryChangeKind.Categories);
    }

    public async Task AddToCategoryAsync(string userId, string categoryId, IReadOnlyCollection<long> repositoryIds, CancellationToken cancellationToken = default)
    {
        using IAccountWorkLease lease = _workGate.Enter(userId, cancellationToken);
        await _store.AddToCategoryAsync(userId, categoryId, repositoryIds, lease.CancellationToken);
        _telemetry.TrackMembership(TelemetryTaxonomy.Actions.Add, repositoryIds.Count);
        _changes.RaiseChanged(userId, StarLibraryChangeKind.Categories);
        _changes.RaiseChanged(userId, StarLibraryChangeKind.Items);
    }

    public async Task RemoveFromCategoryAsync(string userId, string categoryId, IReadOnlyCollection<long> repositoryIds, CancellationToken cancellationToken = default)
    {
        using IAccountWorkLease lease = _workGate.Enter(userId, cancellationToken);
        await _store.RemoveFromCategoryAsync(userId, categoryId, repositoryIds, lease.CancellationToken);
        _telemetry.TrackMembership(TelemetryTaxonomy.Actions.Remove, repositoryIds.Count);
        _changes.RaiseChanged(userId, StarLibraryChangeKind.Categories);
        _changes.RaiseChanged(userId, StarLibraryChangeKind.Items);
    }

    public Task UnstarAsync(string accessToken, string userId, StarLibraryItem item, CancellationToken cancellationToken = default) =>
        _outbox.UnstarAsync(accessToken, userId, item, cancellationToken);

    public Task RestoreStarAsync(
        string accessToken,
        string userId,
        StarLibraryItem item,
        IReadOnlyList<string> categoryIds,
        CancellationToken cancellationToken = default) =>
        _outbox.RestoreStarAsync(accessToken, userId, item, categoryIds, cancellationToken);

    public Task FlushPendingMutationsAsync(
        string accessToken,
        string userId,
        CancellationToken cancellationToken = default) =>
        _outbox.FlushAsync(accessToken, userId, cancellationToken);

    public Task NotifyRepositoryStarStateChangedAsync(
        string accessToken,
        string userId,
        string fullName,
        bool isStarred,
        CancellationToken cancellationToken = default) =>
        _stateChanges.ProcessAsync(accessToken, userId, fullName, isStarred, cancellationToken);

    public Task NotifyRepositoryStarStateChangedAsync(
        string accessToken,
        string userId,
        GitHubRepository repository,
        bool isStarred,
        CancellationToken cancellationToken = default) =>
        _stateChanges.ProcessAsync(accessToken, userId, repository, isStarred, cancellationToken);

    public void Dispose()
    {
        if (!_workGate.TryClose())
        {
            return;
        }

        _synchronizer.Dispose();
        _outbox.Dispose();
        _stateChanges.ClearAllState();
    }

    private void ScheduleSynchronization(string accessToken, string userId) =>
        _ = _taskCoordinator.RunAsync(
            token => _synchronizer.SynchronizeAsync(accessToken, userId, forceFull: false, token),
            new ApplicationTaskOptions("stars.synchronize", userId));
}
