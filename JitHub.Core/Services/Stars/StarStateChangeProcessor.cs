using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Helpers;
using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.Services.Accounts;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.Lifecycle;
using JitHub.Core.Services.Repositories;
using JitHub.Core.Services.Telemetry;

namespace JitHub.Core.Services.Stars;

/// <summary>
/// Updates the local library after a repository is starred or unstarred elsewhere in the app.
/// GitHub already has these changes, so one that can't be saved locally is queued and retried.
/// </summary>
internal sealed class StarStateChangeProcessor
{
    private readonly IStarLibraryStore _store;
    private readonly IStarLibraryRecoveryStore _recoveryStore;
    private readonly IGitHubRepositoryQueryService _repositoryQueryService;
    private readonly StarLibraryWorkGate _workGate;
    private readonly StarLibraryChangePublisher _changes;
    private readonly StarLibraryEventTelemetry _telemetry;
    private readonly IApplicationTaskCoordinator _taskCoordinator;
    private readonly Action<string, string> _scheduleSynchronization;
    private readonly ConcurrentDictionary<string, StarLibraryDegradedState> _degradedStates = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, byte> _scheduledRetries = new(StringComparer.Ordinal);

    /// <param name="scheduleSynchronization">
    /// Starts a background sync. Its arguments are the access token and the user ID. This is a
    /// callback because the synchronizer uses this class to replay saved changes.
    /// </param>
    public StarStateChangeProcessor(
        IStarLibraryStore store,
        IStarLibraryRecoveryStore recoveryStore,
        IGitHubRepositoryQueryService repositoryQueryService,
        StarLibraryWorkGate workGate,
        StarLibraryChangePublisher changes,
        StarLibraryEventTelemetry telemetry,
        IApplicationTaskCoordinator taskCoordinator,
        Action<string, string> scheduleSynchronization)
    {
        _store = store;
        _recoveryStore = recoveryStore;
        _repositoryQueryService = repositoryQueryService;
        _workGate = workGate;
        _changes = changes;
        _telemetry = telemetry;
        _taskCoordinator = taskCoordinator;
        _scheduleSynchronization = scheduleSynchronization;
    }

    public StarLibraryDegradedState GetDegradedState(string userId) =>
        _degradedStates.TryGetValue(userId, out StarLibraryDegradedState? state)
            ? state
            : StarLibraryDegradedState.Healthy;

    public async Task ProcessAsync(
        string accessToken,
        string userId,
        string fullName,
        bool isStarred,
        CancellationToken cancellationToken)
    {
        using IAccountWorkLease lease = _workGate.Enter(userId, cancellationToken);
        cancellationToken = lease.CancellationToken;
        GitHubRepository? repository = isStarred
            ? await TryLoadRepositoryAsync(accessToken, userId, fullName, cancellationToken)
            : null;
        await ApplyAsync(
            accessToken,
            userId,
            fullName,
            repository,
            isStarred,
            cancellationToken);
    }

    public async Task ProcessAsync(
        string accessToken,
        string userId,
        GitHubRepository repository,
        bool isStarred,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(repository);
        using IAccountWorkLease lease = _workGate.Enter(userId, cancellationToken);
        string fullName = string.IsNullOrWhiteSpace(repository.FullName)
            ? $"{repository.Owner.Login}/{repository.Name}"
            : repository.FullName;
        await ApplyAsync(
            accessToken,
            userId,
            fullName,
            repository,
            isStarred,
            lease.CancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Saves queued changes to the library. Returns false and schedules a retry if one
    /// still can't be saved.
    /// </summary>
    public async Task<bool> TryReplayAsync(
        string accessToken,
        string userId,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<StarLibraryRecoveryEntry> entries = await _recoveryStore.ReadAsync(userId, cancellationToken);
        if (entries.Count == 0)
        {
            SetDegradedState(userId, StarLibraryDegradedState.Healthy);
            return true;
        }

        foreach (StarLibraryRecoveryEntry entry in entries)
        {
            try
            {
                await ApplyLocallyAsync(
                    entry.UserId,
                    entry.FullName,
                    entry.Repository,
                    entry.DesiredStarred,
                    cancellationToken);
                await _recoveryStore.RemoveAsync(entry.Id, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                await _recoveryStore.EnqueueAsync(
                    entry with
                    {
                        AttemptCount = entry.AttemptCount + 1,
                        LastError = UserFacingError.For(ex, UserFacingErrorKind.Action, "stars-recovery")
                    },
                    CancellationToken.None);
                SetDegradedState(
                    userId,
                    new StarLibraryDegradedState(
                        true,
                        entries.Count,
                        "A local Stars library update is waiting to be retried."));
                ScheduleRetry(accessToken, userId);
                return false;
            }
        }

        SetDegradedState(userId, StarLibraryDegradedState.Healthy);
        await PublishAsync(accessToken, userId, cancellationToken);
        return true;
    }

    public void ClearAccountState(string partition)
    {
        _degradedStates.TryRemove(partition, out _);
        _scheduledRetries.TryRemove(partition, out _);
    }

    public void ClearAllState()
    {
        _degradedStates.Clear();
        _scheduledRetries.Clear();
    }

    private async Task<GitHubRepository?> TryLoadRepositoryAsync(
        string accessToken,
        string userId,
        string fullName,
        CancellationToken cancellationToken)
    {
        if (!TrySplitFullName(fullName, out string owner, out string name))
        {
            return null;
        }

        try
        {
            CachedResult<GitHubRepository> result = await _repositoryQueryService.GetRepositoryAsync(
                accessToken,
                userId,
                owner,
                name,
                QueryFetchPolicy.StaleFirst,
                GitHubRequestPriority.BackgroundRefresh,
                cancellationToken);
            _telemetry.TrackHydration(
                result.Value is null
                    ? TelemetryTaxonomy.Results.Empty
                    : TelemetryTaxonomy.Results.Success,
                result.CacheState.ToString().ToLowerInvariant());
            return result.Value;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            HandledFailureReporter.Report(ex, "stars-hydrate-before-synchronization");
            _telemetry.TrackAction(TelemetryTaxonomy.Actions.Hydrate, TelemetryTaxonomy.Results.Error);
            return null;
        }
    }

    private async Task ApplyAsync(
        string accessToken,
        string userId,
        string fullName,
        GitHubRepository? repository,
        bool isStarred,
        CancellationToken cancellationToken)
    {
        try
        {
            await ApplyLocallyAsync(
                userId,
                fullName,
                repository,
                isStarred,
                cancellationToken);
            await RemoveSupersededRecoveryAsync(userId, fullName, cancellationToken);
            await PublishAsync(accessToken, userId, cancellationToken);
        }
        catch (Exception ex) when (ex is not StarLibraryDegradedException and not OperationCanceledException)
        {
            StarLibraryRecoveryEntry recovery = new(
                Guid.NewGuid().ToString("N"),
                userId,
                fullName,
                repository,
                isStarred,
                DateTimeOffset.UtcNow,
                0,
                UserFacingError.For(ex, UserFacingErrorKind.Refresh, "stars-recovery"));
            try
            {
                await _recoveryStore.EnqueueAsync(recovery, CancellationToken.None);
            }
            catch (Exception recoveryException)
            {
                throw new StarLibraryDegradedException(
                    "GitHub updated the star, but JitHub could not persist its local recovery record.",
                    new AggregateException(ex, recoveryException));
            }

            SetDegradedState(
                userId,
                new StarLibraryDegradedState(
                    true,
                    (await _recoveryStore.ReadAsync(userId, CancellationToken.None)).Count,
                    "GitHub updated the star. The local Stars library update is queued for retry."));
            await PublishAsync(accessToken, userId, cancellationToken);
            ScheduleRetry(accessToken, userId);
            throw new StarLibraryDegradedException(
                "GitHub updated the star. The local Stars library update is queued for retry.",
                ex);
        }
    }

    private async Task ApplyLocallyAsync(
        string userId,
        string fullName,
        GitHubRepository? repository,
        bool isStarred,
        CancellationToken cancellationToken)
    {
        if (!isStarred)
        {
            if (repository is { Id: > 0 })
            {
                await _store.ApplyPendingUnstarAsync(
                    CreatePendingMutation(userId, repository, desiredStarred: false),
                    cancellationToken);
            }
            else
            {
                await _store.RemoveRepositoryByFullNameAsync(userId, fullName, cancellationToken);
            }

            return;
        }

        if (repository is not { Id: > 0 })
        {
            throw new InvalidOperationException("The newly starred repository is not available for local indexing yet.");
        }

        IReadOnlyList<string> categoryIds = await _store.GetCategoryIdsAsync(
            userId,
            repository.Id,
            cancellationToken);
        await _store.ApplyPendingRestoreAsync(
            CreatePendingMutation(userId, repository, desiredStarred: true),
            new GitHubStarredRepository
            {
                Repository = repository,
                StarredAt = DateTimeOffset.UtcNow
            },
            categoryIds,
            cancellationToken);
    }

    private async Task PublishAsync(
        string accessToken,
        string userId,
        CancellationToken cancellationToken)
    {
        try
        {
            await _changes.InvalidateStarViewsAsync(userId, cancellationToken);
        }
        finally
        {
            // Invalidate first so visible Home/Profile subscribers cannot race back into a
            // still-valid projection after receiving the change notification.
            _changes.RaiseChanged(userId, StarLibraryChangeKind.Items);
            _changes.RaiseChanged(userId, StarLibraryChangeKind.Categories);
            _changes.RaiseChanged(userId, StarLibraryChangeKind.ProjectionInvalidated);
            _scheduleSynchronization(accessToken, userId);
        }
    }

    private async Task RemoveSupersededRecoveryAsync(
        string userId,
        string fullName,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<StarLibraryRecoveryEntry> entries = await _recoveryStore.ReadAsync(userId, cancellationToken);
        foreach (StarLibraryRecoveryEntry entry in entries.Where(entry =>
            string.Equals(entry.FullName, fullName, StringComparison.OrdinalIgnoreCase)))
        {
            await _recoveryStore.RemoveAsync(entry.Id, cancellationToken);
        }

        IReadOnlyList<StarLibraryRecoveryEntry> remaining = await _recoveryStore.ReadAsync(userId, cancellationToken);
        SetDegradedState(
            userId,
            remaining.Count == 0
                ? StarLibraryDegradedState.Healthy
                : new StarLibraryDegradedState(true, remaining.Count, "Local Stars library updates are waiting to be retried."));
    }

    private void SetDegradedState(string userId, StarLibraryDegradedState state)
    {
        _degradedStates[userId] = state;
        _changes.RaiseChanged(userId, StarLibraryChangeKind.Degraded);
    }

    private void ScheduleRetry(string accessToken, string userId)
    {
        if (!_scheduledRetries.TryAdd(userId, 0))
        {
            return;
        }

        _ = _taskCoordinator.RunAsync(
            async cancellationToken =>
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(10), cancellationToken);
                    using IAccountWorkLease lease = _workGate.Enter(userId, cancellationToken);
                    await TryReplayAsync(accessToken, userId, lease.CancellationToken);
                }
                finally
                {
                    _scheduledRetries.TryRemove(userId, out _);
                }
            },
            new ApplicationTaskOptions("stars.recovery_retry", userId));
    }

    private static StarPendingMutation CreatePendingMutation(
        string userId,
        GitHubRepository repository,
        bool desiredStarred) =>
        new(
            userId,
            repository.Id,
            repository.Owner.Login,
            repository.Name,
            desiredStarred,
            DateTimeOffset.UtcNow,
            0,
            string.Empty);

    private static bool TrySplitFullName(string fullName, out string owner, out string name)
    {
        string[] parts = fullName.Split('/', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        owner = parts.Length == 2 ? parts[0] : string.Empty;
        name = parts.Length == 2 ? parts[1] : string.Empty;
        return parts.Length == 2;
    }
}
