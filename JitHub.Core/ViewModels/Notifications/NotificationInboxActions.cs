using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub.Notifications;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.Notifications;
using JitHub.Core.Services.Telemetry;

namespace JitHub.Core.ViewModels.Notifications;

/// <summary>
/// Marks notifications read and changes thread subscriptions for the
/// Notifications page. Each change shows at once, is recorded with the inbox
/// so loads in progress go stale, and is undone when GitHub refuses it.
/// </summary>
internal sealed class NotificationInboxActions
{
    private static readonly TimeSpan MarkReadAfterOpenDelay = TimeSpan.FromMilliseconds(250);

    private readonly IGitHubNotificationQueryService _queryService;
    private readonly NotificationAccountSession _session;
    private readonly NotificationInboxState _inboxState;
    private readonly NotificationThreadList _threads;
    private readonly NotificationsPageTelemetry _telemetry;
    private readonly TimeProvider _timeProvider;
    private readonly INotificationsPageProjection _page;
    private int _activeItemMutations;

    public NotificationInboxActions(
        IGitHubNotificationQueryService queryService,
        NotificationAccountSession session,
        NotificationInboxState inboxState,
        NotificationThreadList threads,
        NotificationsPageTelemetry telemetry,
        TimeProvider timeProvider,
        INotificationsPageProjection page)
    {
        _queryService = queryService;
        _session = session;
        _inboxState = inboxState;
        _threads = threads;
        _telemetry = telemetry;
        _timeProvider = timeProvider;
        _page = page;
    }

    /// <summary>
    /// True when no change is in progress and something is unread, in the
    /// account-wide count or in the loaded threads.
    /// </summary>
    public bool CanMarkAllRead =>
        !_page.IsMarkAllReadInProgress &&
        _activeItemMutations == 0 &&
        (_inboxState.UnreadCount > 0 || _threads.HasUnread);

    /// <summary>Marks a notification read shortly after it was opened.</summary>
    public async Task MarkReadAfterOpenAsync(
        NotificationViewItem item,
        CancellationToken cancellationToken)
    {
        // Opening the destination is the primary interaction. The notification
        // transport can perform synchronous setup before its first await, so give
        // navigation and its first frame an uncontested turn before starting this
        // best-effort secondary mutation.
        await Task.Delay(MarkReadAfterOpenDelay, _timeProvider, cancellationToken);
        await MarkReadAsync(item, cancellationToken);
    }

    /// <summary>
    /// Marks an unread notification read. In the Unread list the row leaves once
    /// GitHub accepts the change.
    /// </summary>
    public async Task MarkReadAsync(NotificationViewItem item, CancellationToken cancellationToken)
    {
        await _session.RefreshAsync(cancellationToken);
        if (_page.IsMarkAllReadInProgress || item.IsBusy || !item.IsUnread || !_session.TryGet(out string token, out string userId))
        {
            return;
        }

        bool previous = item.IsUnread;
        NotificationMutationLease lease = _inboxState.BeginReadStateMutation(userId, item.StableKey, previous, isUnread: false);
        BeginItemMutation(item);
        item.IsUnread = false;
        try
        {
            await _queryService.MarkThreadReadAsync(token, userId, item.StableKey, cancellationToken);

            if (_page.SelectedFilter == NotificationListFilter.Unread)
            {
                _threads.Remove(item.StableKey);
                _page.ApplyVisibleRows();
            }

            _inboxState.CompleteMutation(lease);
            _telemetry.TrackAction(TelemetryTaxonomy.Actions.MarkRead, TelemetryTaxonomy.Results.Success);
        }
        catch (OperationCanceledException)
        {
            item.IsUnread = previous;
            _inboxState.RollbackMutation(lease);
            _telemetry.TrackAction(TelemetryTaxonomy.Actions.MarkRead, TelemetryTaxonomy.Results.Cancelled);
        }
        catch (Exception)
        {
            item.IsUnread = previous;
            _inboxState.RollbackMutation(lease);
            _page.ShowError(NotificationsPageText.MarkReadFailed);
            _telemetry.TrackAction(TelemetryTaxonomy.Actions.MarkRead, TelemetryTaxonomy.Results.Error);
        }
        finally
        {
            EndItemMutation(item);
        }
    }

    /// <summary>Follows the thread, or unsubscribes when it is followed.</summary>
    public async Task ToggleSubscriptionAsync(NotificationViewItem? item)
    {
        if (item is null || item.IsBusy)
        {
            return;
        }

        await EnsureSubscriptionStateAsync(item);
        await _session.RefreshAsync(_page.LifetimeToken);
        if (!item.IsSubscriptionStateKnown || item.IsBusy || !_session.TryGet(out string token, out string userId))
        {
            return;
        }

        bool shouldSubscribe = !item.IsSubscribed;
        await ChangeSubscriptionAsync(
            item,
            userId,
            shouldSubscribe ? TelemetryTaxonomy.Actions.Follow : TelemetryTaxonomy.Actions.Unsubscribe,
            NotificationsPageText.FollowFailed,
            () =>
            {
                item.IsSubscribed = shouldSubscribe;
                if (shouldSubscribe)
                {
                    item.IsMuted = false;
                }
            },
            shouldSubscribe
                ? cancellationToken => _queryService.SubscribeThreadAsync(token, userId, item.StableKey, cancellationToken)
                : async cancellationToken =>
                {
                    await _queryService.UnsubscribeThreadAsync(token, userId, item.StableKey, cancellationToken);
                    return new GitHubNotificationSubscription();
                });
    }

    /// <summary>Mutes the thread, or unmutes and follows it when it is muted.</summary>
    public async Task ToggleMuteAsync(NotificationViewItem? item)
    {
        if (item is null || item.IsBusy)
        {
            return;
        }

        await EnsureSubscriptionStateAsync(item);
        await _session.RefreshAsync(_page.LifetimeToken);
        if (!item.IsSubscriptionStateKnown || item.IsBusy || !_session.TryGet(out string token, out string userId))
        {
            return;
        }

        bool shouldMute = !item.IsMuted;
        await ChangeSubscriptionAsync(
            item,
            userId,
            shouldMute ? TelemetryTaxonomy.Actions.Mute : TelemetryTaxonomy.Actions.Unmute,
            NotificationsPageText.MuteFailed,
            () =>
            {
                item.IsMuted = shouldMute;
                if (!shouldMute)
                {
                    item.IsSubscribed = true;
                }
            },
            shouldMute
                ? cancellationToken => _queryService.MuteThreadAsync(token, userId, item.StableKey, cancellationToken)
                : cancellationToken => _queryService.UnmuteThreadAsync(token, userId, item.StableKey, cancellationToken));
    }

    /// <summary>
    /// Loads the thread's subscription state when the row does not know it yet.
    /// The token is renewed even when there is no row.
    /// </summary>
    public async Task EnsureSubscriptionStateAsync(NotificationViewItem? item)
    {
        await _session.RefreshAsync(_page.LifetimeToken);
        if (item is null || item.IsSubscriptionStateKnown || item.IsBusy || !_session.TryGet(out string token, out string userId))
        {
            return;
        }

        item.IsBusy = true;
        try
        {
            CachedResult<GitHubNotificationSubscription> result = await _queryService.GetSubscriptionAsync(
                token,
                userId,
                item.StableKey,
                QueryFetchPolicy.StaleFirst,
                _page.LifetimeToken);
            if (result.Value is not null)
            {
                item.ApplySubscription(result.Value);
            }
        }
        catch (OperationCanceledException)
        {
            // The page closed; the state stays unknown and the next action asks again.
        }
        catch (Exception)
        {
            _page.ShowError(NotificationsPageText.SubscriptionUnavailable);
        }
        finally
        {
            item.IsBusy = false;
        }
    }

    /// <summary>
    /// Marks every notification read. The loaded threads show as read at once;
    /// in the Unread list they leave once GitHub accepts the change.
    /// </summary>
    public async Task MarkAllReadAsync()
    {
        await _session.RefreshAsync(_page.LifetimeToken);
        if (!CanMarkAllRead || !_session.TryGet(out string token, out string userId))
        {
            return;
        }

        (GitHubNotificationThread Thread, bool WasUnread)[] priorStates = _threads.Threads
            .Select(static thread => (thread, thread.Unread))
            .ToArray();
        NotificationMutationLease lease = _inboxState.BeginMarkAllReadMutation(userId);
        _page.IsMarkAllReadInProgress = true;
        foreach ((GitHubNotificationThread thread, _) in priorStates)
        {
            thread.Unread = false;
        }

        foreach (NotificationViewItem item in _page.Rows)
        {
            item.IsBusy = true;
        }

        _page.ApplyVisibleRows();

        try
        {
            await _queryService.MarkAllReadAsync(token, userId, _page.LifetimeToken);
            if (_page.SelectedFilter == NotificationListFilter.Unread)
            {
                _threads.Clear();
                _page.ApplyVisibleRows();
            }

            _inboxState.CompleteMutation(lease);
            _telemetry.TrackAction(TelemetryTaxonomy.Actions.MarkAllRead, TelemetryTaxonomy.Results.Success);
        }
        catch (OperationCanceledException)
        {
            RestoreReadStates(priorStates);
            _inboxState.RollbackMutation(lease);
            _telemetry.TrackAction(TelemetryTaxonomy.Actions.MarkAllRead, TelemetryTaxonomy.Results.Cancelled);
        }
        catch (Exception)
        {
            RestoreReadStates(priorStates);
            _inboxState.RollbackMutation(lease);

            _page.ShowError(NotificationsPageText.MarkAllReadFailed);
            _telemetry.TrackAction(TelemetryTaxonomy.Actions.MarkAllRead, TelemetryTaxonomy.Results.Error);
        }
        finally
        {
            foreach (NotificationViewItem item in _page.Rows)
            {
                item.IsBusy = false;
            }

            _page.IsMarkAllReadInProgress = false;
            _page.RefreshMarkAllReadAvailability();
        }
    }

    /// <summary>
    /// Shows a follow or mute change on the row at once, sends it, and applies the
    /// state GitHub returns, or puts the row back when the request fails.
    /// </summary>
    private async Task ChangeSubscriptionAsync(
        NotificationViewItem item,
        string userId,
        string action,
        string failureMessage,
        Action showPendingState,
        Func<CancellationToken, Task<GitHubNotificationSubscription>> request)
    {
        bool previousSubscribed = item.IsSubscribed;
        bool previousMuted = item.IsMuted;
        NotificationMutationLease lease = _inboxState.BeginSubscriptionMutation(userId);
        BeginItemMutation(item);
        showPendingState();

        try
        {
            GitHubNotificationSubscription result = await request(_page.LifetimeToken);
            item.ApplySubscription(result);

            _inboxState.CompleteMutation(lease);
            _telemetry.TrackAction(action, TelemetryTaxonomy.Results.Success);
        }
        catch (OperationCanceledException)
        {
            RestoreSubscriptionState(item, previousSubscribed, previousMuted);
            _inboxState.RollbackMutation(lease);
            _telemetry.TrackAction(action, TelemetryTaxonomy.Results.Cancelled);
        }
        catch (Exception)
        {
            RestoreSubscriptionState(item, previousSubscribed, previousMuted);
            _inboxState.RollbackMutation(lease);
            _page.ShowError(failureMessage);
            _telemetry.TrackAction(action, TelemetryTaxonomy.Results.Error);
        }
        finally
        {
            EndItemMutation(item);
        }
    }

    private void BeginItemMutation(NotificationViewItem item)
    {
        _activeItemMutations++;
        _page.RefreshMarkAllReadAvailability();
        item.IsBusy = true;
    }

    private void EndItemMutation(NotificationViewItem item)
    {
        item.IsBusy = false;
        _activeItemMutations--;
        _page.RefreshMarkAllReadAvailability();
    }

    private void RestoreReadStates(IEnumerable<(GitHubNotificationThread Thread, bool WasUnread)> priorStates)
    {
        foreach ((GitHubNotificationThread thread, bool wasUnread) in priorStates)
        {
            thread.Unread = wasUnread;
        }

        _page.ApplyVisibleRows();
    }

    private static void RestoreSubscriptionState(
        NotificationViewItem item,
        bool wasSubscribed,
        bool wasMuted)
    {
        item.IsSubscribed = wasSubscribed;
        item.IsMuted = wasMuted;
        item.IsSubscriptionStateKnown = true;
    }
}
