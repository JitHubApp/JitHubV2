using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Helpers;
using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.Services.Accounts;
using JitHub.Core.Services.Authentication;
using JitHub.Core.Services.GitHub;
using JitHub.Core.Services.Lifecycle;
using JitHub.Core.Services.Telemetry;

namespace JitHub.Core.Services.Stars;

/// <summary>
/// Saves changes made in the star library, then sends them to GitHub in order.
/// Only one send runs at a time for each account.
/// </summary>
internal sealed partial class StarMutationOutbox : IDisposable
{
    private readonly IStarLibraryStore _store;
    private readonly IGitHubClientService _clientService;
    private readonly StarLibraryWorkGate _workGate;
    private readonly StarLibraryChangePublisher _changes;
    private readonly StarLibraryEventTelemetry _telemetry;
    private readonly IApplicationTaskCoordinator _taskCoordinator;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _sendGates = new(StringComparer.Ordinal);

    public StarMutationOutbox(
        IStarLibraryStore store,
        IGitHubClientService clientService,
        StarLibraryWorkGate workGate,
        StarLibraryChangePublisher changes,
        StarLibraryEventTelemetry telemetry,
        IApplicationTaskCoordinator taskCoordinator)
    {
        _store = store;
        _clientService = clientService;
        _workGate = workGate;
        _changes = changes;
        _telemetry = telemetry;
        _taskCoordinator = taskCoordinator;
    }

    public async Task UnstarAsync(
        string accessToken,
        string userId,
        StarLibraryItem item,
        CancellationToken cancellationToken)
    {
        using IAccountWorkLease lease = _workGate.Enter(userId, cancellationToken);
        cancellationToken = lease.CancellationToken;
        StarPendingMutation mutation = CreatePendingMutation(userId, item, desiredStarred: false);
        await _store.ApplyPendingUnstarAsync(mutation, cancellationToken);
        await PublishQueuedAsync(accessToken, userId, TelemetryTaxonomy.Actions.Unstar, cancellationToken);
    }

    public async Task RestoreStarAsync(
        string accessToken,
        string userId,
        StarLibraryItem item,
        IReadOnlyList<string> categoryIds,
        CancellationToken cancellationToken)
    {
        using IAccountWorkLease lease = _workGate.Enter(userId, cancellationToken);
        cancellationToken = lease.CancellationToken;
        StarPendingMutation mutation = CreatePendingMutation(userId, item, desiredStarred: true);
        await _store.ApplyPendingRestoreAsync(
            mutation,
            new GitHubStarredRepository { Repository = item.Repository, StarredAt = item.StarredAt },
            categoryIds,
            cancellationToken);
        await PublishQueuedAsync(accessToken, userId, TelemetryTaxonomy.Actions.UndoUnstar, cancellationToken);
    }

    /// <summary>
    /// Sends saved changes in order and stops at the first failure. That change and any
    /// after it stay saved for the next attempt.
    /// </summary>
    public async Task FlushAsync(
        string accessToken,
        string userId,
        CancellationToken cancellationToken)
    {
        using IAccountWorkLease lease = _workGate.Enter(userId, cancellationToken);
        cancellationToken = lease.CancellationToken;
        SemaphoreSlim gate = _sendGates.GetOrAdd(userId, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            IReadOnlyList<StarPendingMutation> mutations = await _store.GetPendingMutationsAsync(userId, cancellationToken);
            foreach (StarPendingMutation mutation in mutations)
            {
                if (!await TrySendAsync(accessToken, userId, mutation, cancellationToken))
                {
                    break;
                }
            }
        }
        finally
        {
            gate.Release();
        }
    }

    public void ClearAccountState(string partition)
    {
        if (_sendGates.TryRemove(partition, out SemaphoreSlim? gate))
        {
            gate.Dispose();
        }
    }

    public void Dispose()
    {
        foreach (string partition in _sendGates.Keys.ToArray())
        {
            ClearAccountState(partition);
        }
    }

    private async Task PublishQueuedAsync(
        string accessToken,
        string userId,
        string action,
        CancellationToken cancellationToken)
    {
        await _changes.InvalidateStarViewsAsync(userId, cancellationToken);
        _telemetry.TrackAction(action, TelemetryTaxonomy.Results.Queued);
        _changes.RaiseChanged(userId, StarLibraryChangeKind.Items);
        _changes.RaiseChanged(userId, StarLibraryChangeKind.Categories);
        _ = _taskCoordinator.RunAsync(
            token => FlushAsync(accessToken, userId, token),
            new ApplicationTaskOptions("stars.mutation_flush", userId));
    }

    private async Task<bool> TrySendAsync(
        string accessToken,
        string userId,
        StarPendingMutation mutation,
        CancellationToken cancellationToken)
    {
        string action = mutation.DesiredStarred
            ? TelemetryTaxonomy.Actions.SyncStar
            : TelemetryTaxonomy.Actions.SyncUnstar;
        try
        {
            if (!GitHubAuthenticationConstants.IsPublicAccessToken(accessToken))
            {
                await SendAsync(accessToken, mutation, cancellationToken);
            }

            await _store.RemovePendingMutationAsync(
                userId,
                mutation.RepositoryId,
                mutation.DesiredStarred,
                cancellationToken);
            _telemetry.TrackAction(action, TelemetryTaxonomy.Results.Success);
            return true;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            await _store.RecordPendingMutationFailureAsync(
                userId,
                mutation.RepositoryId,
                mutation.DesiredStarred,
                UserFacingError.For(ex, UserFacingErrorKind.Action, "stars-mutation"),
                CancellationToken.None);
            _telemetry.TrackAction(action, TelemetryTaxonomy.Results.Deferred);
            return false;
        }
    }

    private Task SendAsync(
        string accessToken,
        StarPendingMutation mutation,
        CancellationToken cancellationToken) =>
        mutation.DesiredStarred
            ? _clientService.StarRepositoryAsync(
                accessToken,
                mutation.Owner,
                mutation.RepositoryName,
                cancellationToken)
            : _clientService.UnstarRepositoryAsync(
                accessToken,
                mutation.Owner,
                mutation.RepositoryName,
                cancellationToken);

    private static StarPendingMutation CreatePendingMutation(string userId, StarLibraryItem item, bool desiredStarred) =>
        new(
            userId,
            item.Repository.Id,
            item.Repository.Owner.Login,
            item.Repository.Name,
            desiredStarred,
            DateTimeOffset.UtcNow,
            0,
            string.Empty);
}
