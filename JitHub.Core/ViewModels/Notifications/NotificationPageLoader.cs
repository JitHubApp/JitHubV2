using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub.Notifications;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.Me;
using JitHub.Core.Services.Notifications;

namespace JitHub.Core.ViewModels.Notifications;

/// <summary>
/// Loads the Notifications page's threads for the selected filter: the first
/// page, further pages, and the background poll that keeps the first page and
/// the account-wide unread count current. A newer first-page load or filter
/// makes older results stale, and so does a read or subscription change that
/// lands while a page is loading.
/// </summary>
internal sealed class NotificationPageLoader
{
    private enum LoadOutcome
    {
        Finished,
        RetryAfterMutation
    }

    private const int PageSize = 50;
    private static readonly TimeSpan PollInterval = TimeSpan.FromMinutes(1);

    private readonly IGitHubNotificationQueryService _queryService;
    private readonly NotificationAccountSession _session;
    private readonly NotificationInboxState _inboxState;
    private readonly NotificationThreadList _threads;
    private readonly NotificationsPageTelemetry _telemetry;
    private readonly TimeProvider _timeProvider;
    private readonly INotificationsPageProjection _page;
    private CancellationTokenSource? _loadCancellationTokenSource;
    private int _loadedPage;
    private int _loadVersion;

    public NotificationPageLoader(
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

    public bool HasLoadedAPage => _loadedPage > 0;

    /// <summary>
    /// Loads the first page for the selected filter, replacing the rows, and
    /// cancels any earlier first-page load. When a read or subscription change
    /// lands during the load, it waits for the changes to settle and loads again.
    /// </summary>
    public async Task LoadFirstPageAsync(CancellationToken cancellationToken)
    {
        _loadCancellationTokenSource?.Cancel();
        _loadCancellationTokenSource?.Dispose();
        _loadCancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        int version = ++_loadVersion;
        _page.IsLoading = _page.Rows.Count == 0;
        _page.IsErrorVisible = false;
        try
        {
            while (version == _loadVersion)
            {
                LoadOutcome outcome = await LoadPageAsync(
                    1,
                    replace: true,
                    _loadCancellationTokenSource.Token,
                    version);
                if (outcome != LoadOutcome.RetryAfterMutation)
                {
                    break;
                }

                await WaitForInboxMutationsToSettleAsync(_loadCancellationTokenSource.Token);
            }
        }
        finally
        {
            if (version == _loadVersion)
            {
                _page.IsLoading = false;
                _page.UpdateEmptyAndCount();
            }
        }
    }

    /// <summary>Adds the next page to the rows.</summary>
    public Task LoadNextPageAsync(CancellationToken cancellationToken) =>
        LoadPageAsync(_loadedPage + 1, replace: false, cancellationToken);

    /// <summary>Refreshes the first page from the network every poll interval until cancelled.</summary>
    public async Task PollAsync(CancellationToken cancellationToken)
    {
        using PeriodicTimer timer = new(PollInterval, _timeProvider);
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                await SynchronizeVisibleFirstPageAsync(cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // The page was disposed or the account's work was cancelled, which ends polling.
        }
    }

    /// <summary>Cancels the first-page load in progress, if any.</summary>
    public void CancelLoad()
    {
        _loadCancellationTokenSource?.Cancel();
        _loadCancellationTokenSource?.Dispose();
        _loadCancellationTokenSource = null;
    }

    private async Task<LoadOutcome> LoadPageAsync(
        int page,
        bool replace,
        CancellationToken cancellationToken,
        int? expectedVersion = null)
    {
        Stopwatch loadDuration = Stopwatch.StartNew();
        int version = expectedVersion ?? _loadVersion;
        await _session.RefreshAsync(cancellationToken);
        if (!_session.TryGet(out string token, out string userId))
        {
            _page.ShowError(NotificationsPageText.SignInRequired);
            return LoadOutcome.Finished;
        }

        NotificationListFilter requestedFilter = _page.SelectedFilter;
        long inboxGeneration = _inboxState.CaptureMutationGeneration(userId);
        try
        {
            CachedResult<GitHubNotificationThread[]> result = await _queryService.GetPageAsync(
                token,
                userId,
                requestedFilter,
                page,
                PageSize,
                QueryFetchPolicy.StaleFirst,
                cancellationToken);
            if (version != _loadVersion ||
                requestedFilter != _page.SelectedFilter ||
                result.Value is null)
            {
                return LoadOutcome.Finished;
            }

            if (!_inboxState.IsCurrentMutationGeneration(userId, inboxGeneration))
            {
                return LoadOutcome.RetryAfterMutation;
            }

            if (replace && result.RefreshError is null)
            {
                _threads.Clear();
            }

            _threads.AddPage(result.Value);
            _loadedPage = page;
            _page.HasMore = result.Value.Length == PageSize;
            _threads.Completeness = _page.HasMore || result.RefreshError is not null
                ? PagedDataCompleteness.Partial
                : PagedDataCompleteness.Complete;
            _page.ApplyVisibleRows();
            if (result.RefreshError is not null)
            {
                _page.ShowError(NotificationsPageText.RefreshFailure(_threads.Count, NotificationsPageText.SyncIncomplete));
            }

            if (requestedFilter == NotificationListFilter.Unread)
            {
                UpdateAccountWideInboxState(
                    userId,
                    _threads.Threads,
                    _page.HasMore,
                    result.FetchedAt,
                    inboxGeneration);
            }

            _telemetry.TrackListLoaded(result, _threads.Count, loadDuration.Elapsed);
            return LoadOutcome.Finished;
        }
        catch (OperationCanceledException)
        {
            _telemetry.TrackListLoadCancelled(loadDuration.Elapsed);
            throw;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _threads.Completeness = PagedDataCompleteness.Partial;
            _page.UpdateEmptyAndCount();
            _page.ShowError(_page.Rows.Count == 0
                ? NotificationsPageText.LoadFailed
                : NotificationsPageText.RefreshFailure(_threads.Count, NotificationsPageText.MoreLoadFailed));
            _telemetry.TrackListLoadFailed(ex, loadDuration.Elapsed);
            return LoadOutcome.Finished;
        }
    }

    private async Task WaitForInboxMutationsToSettleAsync(CancellationToken cancellationToken)
    {
        while (_inboxState.HasActiveMutations)
        {
            TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
            PropertyChangedEventHandler? handler = null;
            handler = (_, args) =>
            {
                if ((string.IsNullOrEmpty(args.PropertyName) ||
                     args.PropertyName == nameof(NotificationInboxState.HasActiveMutations)) &&
                    !_inboxState.HasActiveMutations)
                {
                    completion.TrySetResult();
                }
            };

            _inboxState.PropertyChanged += handler;
            try
            {
                if (!_inboxState.HasActiveMutations)
                {
                    return;
                }

                await completion.Task.WaitAsync(cancellationToken);
            }
            finally
            {
                _inboxState.PropertyChanged -= handler;
            }
        }
    }

    /// <summary>
    /// Puts a fresh first page ahead of the loaded rows, unless a newer load, a
    /// filter change or a read or subscription change made it stale. On another
    /// filter, it also refreshes the account-wide unread count.
    /// </summary>
    private async Task SynchronizeVisibleFirstPageAsync(CancellationToken cancellationToken)
    {
        await _session.RefreshAsync(cancellationToken);
        if (!_session.TryGet(out string token, out string userId))
        {
            return;
        }

        NotificationListFilter requestedFilter = _page.SelectedFilter;
        int requestedVersion = _loadVersion;
        long inboxGeneration = _inboxState.CaptureMutationGeneration(userId);
        try
        {
            CachedResult<GitHubNotificationThread[]> result = await _queryService.GetPageAsync(
                token,
                userId,
                requestedFilter,
                1,
                PageSize,
                QueryFetchPolicy.NetworkOnly,
                cancellationToken);
            if (result.Value is null ||
                requestedVersion != _loadVersion ||
                requestedFilter != _page.SelectedFilter ||
                !_inboxState.IsCurrentMutationGeneration(userId, inboxGeneration))
            {
                return;
            }

            _threads.ReplaceFirstPage(result.Value);
            _page.ApplyVisibleRows();
            _page.HasMore = result.Value.Length == PageSize;
            _threads.Completeness = _page.HasMore || result.RefreshError is not null
                ? PagedDataCompleteness.Partial
                : PagedDataCompleteness.Complete;
            if (requestedFilter == NotificationListFilter.Unread)
            {
                UpdateAccountWideInboxState(
                    userId,
                    result.Value,
                    _page.HasMore,
                    result.FetchedAt,
                    inboxGeneration);
            }
            else
            {
                await RefreshAccountWideUnreadCountAsync(token, userId, cancellationToken);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _page.ShowError(NotificationsPageText.RefreshFailure(_threads.Count, NotificationsPageText.BackgroundSyncUnavailable));
        }
    }

    private async Task RefreshAccountWideUnreadCountAsync(
        string token,
        string userId,
        CancellationToken cancellationToken)
    {
        long generation = _inboxState.CaptureMutationGeneration(userId);
        CachedResult<GitHubNotificationThread[]> result = await _queryService.GetPageAsync(
            token,
            userId,
            NotificationListFilter.Unread,
            1,
            PageSize,
            QueryFetchPolicy.NetworkOnly,
            cancellationToken);
        if (result.Value is null || !_inboxState.IsCurrentMutationGeneration(userId, generation))
        {
            return;
        }

        UpdateAccountWideInboxState(
            userId,
            result.Value,
            result.Value.Length == PageSize,
            result.FetchedAt,
            generation);
    }

    private void UpdateAccountWideInboxState(
        string userId,
        IEnumerable<GitHubNotificationThread> threads,
        bool isPartial,
        DateTimeOffset? fetchedAt,
        long mutationGeneration)
    {
        _inboxState.ApplySnapshot(
            userId,
            threads,
            isPartial,
            fetchedAt,
            NotificationCountSource.AccountWideWorkspace,
            mutationGeneration);
    }
}
