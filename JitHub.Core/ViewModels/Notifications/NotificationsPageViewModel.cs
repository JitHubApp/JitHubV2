using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JitHub.Core.Models.GitHub.Notifications;
using JitHub.Core.Services.Accounts;
using JitHub.Core.Services.Authentication;
using JitHub.Core.Services.Lifecycle;
using JitHub.Core.Services.Notifications;
using JitHub.Core.Services.Telemetry;
using JitHub.Core.ViewModels.Collections;

namespace JitHub.Core.ViewModels.Notifications;

/// <summary>
/// The Notifications page. It holds what the page binds to; loading and polling
/// are in <see cref="NotificationPageLoader"/>, read and subscription changes are
/// in <see cref="NotificationInboxActions"/>, and hover prefetch is in
/// <see cref="NotificationDestinationPrefetcher"/>.
/// </summary>
public sealed partial class NotificationsPageViewModel : ObservableObject, IDisposable, INotificationsPageProjection
{
    private readonly Action<GitHubNotificationThread, string> _openNotification;
    private readonly IApplicationTaskCoordinator _taskCoordinator;
    private readonly NotificationAccountSession _session;
    private readonly NotificationsPageTelemetry _telemetry;
    private readonly NotificationThreadList _threads = new();
    private readonly NotificationPageLoader _loader;
    private readonly NotificationInboxActions _actions;
    private readonly NotificationDestinationPrefetcher? _prefetcher;
    private CancellationTokenSource? _lifetimeCancellationTokenSource;
    private bool _initialized;
    private Task _pollTask = Task.CompletedTask;
    private Task _automaticMutationTask = Task.CompletedTask;

    /// <param name="timeProvider">
    /// The clock for the poll, the mark-read delay after opening, and the hover
    /// delay before prefetching. The system clock when null.
    /// </param>
    public NotificationsPageViewModel(
        IGitHubNotificationQueryService queryService,
        IAuthService authService,
        IAccountService accountService,
        ITelemetryService telemetry,
        NotificationInboxState inboxState,
        Action<GitHubNotificationThread, string> openNotification,
        IApplicationTaskCoordinator? taskCoordinator = null,
        Func<GitHubNotificationThread, CancellationToken, Task>? prefetchNotification = null,
        TimeProvider? timeProvider = null)
    {
        TimeProvider time = timeProvider ?? TimeProvider.System;
        _openNotification = openNotification;
        _taskCoordinator = taskCoordinator ?? new ApplicationTaskCoordinator();
        _session = new NotificationAccountSession(authService, accountService);
        _telemetry = new NotificationsPageTelemetry(telemetry);
        _loader = new NotificationPageLoader(queryService, _session, inboxState, _threads, _telemetry, time, this);
        _actions = new NotificationInboxActions(queryService, _session, inboxState, _threads, _telemetry, time, this);
        _prefetcher = prefetchNotification is null
            ? null
            : new NotificationDestinationPrefetcher(prefetchNotification, time);
    }

    public KeyedObservableCollection<NotificationViewItem, GitHubNotificationThread> Notifications { get; } = [];

    public IReadOnlyList<string> FilterOptions { get; } =
        (string[])["Unread", "All", "Participating"];

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial NotificationListFilter SelectedFilter { get; set; } = NotificationListFilter.Unread;

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial bool IsLoadingMore { get; set; }

    [ObservableProperty]
    public partial bool HasMore { get; set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    [ObservableProperty]
    public partial bool IsErrorVisible { get; set; }

    [ObservableProperty]
    public partial string ErrorMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ResultCountText { get; set; } = "0 notifications";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(MarkAllReadCommand))]
    public partial bool IsMarkAllReadInProgress { get; set; }

    IReadOnlyList<NotificationViewItem> INotificationsPageProjection.Rows => Notifications;

    CancellationToken INotificationsPageProjection.LifetimeToken => LifetimeToken;

    private CancellationToken LifetimeToken =>
        _lifetimeCancellationTokenSource?.Token ?? CancellationToken.None;

    public async Task InitializeAsync()
    {
        if (_initialized)
        {
            return;
        }

        _initialized = true;
        _lifetimeCancellationTokenSource = new CancellationTokenSource();
        _telemetry.TrackOpened();
        await _loader.LoadFirstPageAsync(_lifetimeCancellationTokenSource.Token);
        _pollTask = _taskCoordinator.RunAsync(
            _loader.PollAsync,
            new ApplicationTaskOptions("notifications.poll", _session.Partition),
            _lifetimeCancellationTokenSource.Token);
    }

    public async Task ChangeFilterAsync(NotificationListFilter filter)
    {
        if (SelectedFilter == filter && _loader.HasLoadedAPage)
        {
            return;
        }

        SelectedFilter = filter;
        _telemetry.TrackFilterChanged(filter);
        await _loader.LoadFirstPageAsync(LifetimeToken);
    }

    public Task EnsureSubscriptionStateAsync(NotificationViewItem? item) =>
        _actions.EnsureSubscriptionStateAsync(item);

    public Task PrefetchDestinationAsync(NotificationViewItem? item) =>
        item is null || _prefetcher is null
            ? Task.CompletedTask
            : _prefetcher.PrefetchAsync(item);

    public void CancelDestinationPrefetch() => _prefetcher?.Cancel();

    public Task PromoteDestinationPrefetchAsync(NotificationViewItem? item) =>
        item is null || _prefetcher is null
            ? Task.CompletedTask
            : _prefetcher.PromoteAsync(item);

    public void Dispose()
    {
        CancelDestinationPrefetch();
        _loader.CancelLoad();
        _lifetimeCancellationTokenSource?.Cancel();
        _lifetimeCancellationTokenSource?.Dispose();
        _lifetimeCancellationTokenSource = null;
        GC.KeepAlive(_pollTask);
        GC.KeepAlive(_automaticMutationTask);
        _initialized = false;
    }

    void INotificationsPageProjection.ApplyVisibleRows() => ApplyVisibleRows();

    void INotificationsPageProjection.UpdateEmptyAndCount() => UpdateEmptyAndCount();

    void INotificationsPageProjection.ShowError(string message) => ShowError(message);

    void INotificationsPageProjection.RefreshMarkAllReadAvailability() =>
        MarkAllReadCommand.NotifyCanExecuteChanged();

    [RelayCommand]
    private async Task LoadMoreAsync()
    {
        if (!HasMore || IsLoadingMore)
        {
            return;
        }

        IsLoadingMore = true;
        try
        {
            await _loader.LoadNextPageAsync(LifetimeToken);
        }
        finally
        {
            IsLoadingMore = false;
        }
    }

    [RelayCommand]
    private void OpenNotification(NotificationViewItem? item)
    {
        if (item is null)
        {
            return;
        }

        _openNotification(item.Thread, "notifications");
        if (item.IsUnread)
        {
            _automaticMutationTask = _taskCoordinator.RunAsync(
                token => _actions.MarkReadAfterOpenAsync(item, token),
                new ApplicationTaskOptions("notifications.mark_read_after_open", _session.Partition),
                LifetimeToken);
        }
    }

    [RelayCommand]
    private Task MarkReadAsync(NotificationViewItem? item) =>
        item is null ? Task.CompletedTask : _actions.MarkReadAsync(item, LifetimeToken);

    [RelayCommand]
    private Task ToggleSubscriptionAsync(NotificationViewItem? item) =>
        _actions.ToggleSubscriptionAsync(item);

    [RelayCommand]
    private Task ToggleMuteAsync(NotificationViewItem? item) =>
        _actions.ToggleMuteAsync(item);

    [RelayCommand(CanExecute = nameof(CanMarkAllRead))]
    private Task MarkAllReadAsync() => _actions.MarkAllReadAsync();

    private bool CanMarkAllRead() => _actions.CanMarkAllRead;

    partial void OnSearchTextChanged(string value) => ApplyVisibleRows();

    private void ApplyVisibleRows()
    {
        Notifications.ApplySnapshot(
            _threads.Matching(SearchText),
            static thread => thread.Id,
            static item => item.StableKey,
            CreateNotificationItem,
            static (item, thread) => item.ApplyThread(thread));
        UpdateEmptyAndCount();
    }

    private NotificationViewItem CreateNotificationItem(GitHubNotificationThread thread)
    {
        NotificationViewItem item = NotificationViewItem.Create(thread);
        item.OpenCommand = new RelayCommand(() => OpenNotification(item));
        item.MarkReadCommand = new AsyncRelayCommand(() => MarkReadAsync(item));
        item.ToggleSubscriptionCommand = new AsyncRelayCommand(() => ToggleSubscriptionAsync(item));
        item.ToggleMuteCommand = new AsyncRelayCommand(() => ToggleMuteAsync(item));
        return item;
    }

    private void UpdateEmptyAndCount()
    {
        IsEmpty = !IsLoading && Notifications.Count == 0;
        ResultCountText = NotificationsPageText.ResultCount(Notifications.Count, _threads.Count, _threads.Completeness);
        MarkAllReadCommand.NotifyCanExecuteChanged();
    }

    private void ShowError(string message)
    {
        ErrorMessage = message;
        IsErrorVisible = true;
    }
}
