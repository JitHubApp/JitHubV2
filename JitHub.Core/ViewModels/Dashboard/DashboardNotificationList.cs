using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using JitHub.Core.Models.GitHub.Notifications;
using JitHub.Core.Services.Dashboard;
using JitHub.Core.Services.Notifications;
using JitHub.Core.ViewModels.Collections;
using JitHub.Core.ViewModels.Repositories;

namespace JitHub.Core.ViewModels.Dashboard;

/// <summary>
/// Home's latest notifications. Items are keyed by thread and updated in place, and
/// their read state follows the inbox shared with the Notifications page.
/// </summary>
internal sealed class DashboardNotificationList
{
    private const int PreviewCount = 3;
    private const int PartialCountThreshold = 10;

    private readonly IDashboardPageProjection _page;
    private readonly DashboardAccountSession _account;
    private readonly NotificationInboxState _inbox;
    private readonly NotificationOpenWorkflow _openWorkflow;
    private readonly IDashboardNavigator _navigator;
    private readonly DashboardPageTelemetry _telemetry;

    public DashboardNotificationList(
        IDashboardPageProjection page,
        DashboardAccountSession account,
        NotificationInboxState inbox,
        IGitHubNotificationQueryService notificationQueryService,
        IDashboardNavigator navigator,
        DashboardPageTelemetry telemetry)
    {
        _page = page;
        _account = account;
        _inbox = inbox;
        _openWorkflow = new NotificationOpenWorkflow(inbox, notificationQueryService);
        _navigator = navigator;
        _telemetry = telemetry;
    }

    public KeyedObservableCollection<DashboardNotificationItem, GitHubNotificationThread> Items { get; } = [];

    public KeyedObservableCollection<DashboardNotificationItem, DashboardNotificationItem> Preview { get; } = [];

    /// <summary>
    /// Shows the section's threads, unless it failed with nothing new and items are
    /// already shown, then files them in the shared inbox for the signed-in account.
    /// </summary>
    public void Apply(DashboardSectionResult<GitHubNotificationThread[]> section, long notificationGeneration)
    {
        if (section.Value.Length > 0 || !section.HasError || Items.Count == 0)
        {
            Items.ApplySnapshot(
                section.Value,
                DashboardItemKeys.Notification,
                static item => item.Id,
                CreateItem,
                UpdateItem);
        }

        string? token = _account.Token;
        if (!string.IsNullOrWhiteSpace(token))
        {
            _inbox.ApplySnapshot(
                _account.Partition(token),
                section.Value,
                section.Value.Length >= PartialCountThreshold,
                section.FetchedAt,
                NotificationCountSource.HomePreview,
                notificationGeneration);
        }

        _page.AreNotificationsVisible = Items.Count > 0;
        _page.IsNotificationsEmptyStateVisible = Items.Count == 0;
        _page.NotificationStatusText = section.RequiresReconnect
            ? DashboardPageText.Get("Dashboard/Status/ReconnectNotificationData", "Reconnect GitHub to show notification data.")
            : DashboardPageText.SectionStatus(
                section,
                Items.Count,
                DashboardPageText.Get("Dashboard/Entity/Notification", "notification"),
                DashboardPageText.Get("Dashboard/Entity/Notifications", "notifications"));
        _telemetry.TrackSection("notifications", section.CacheState, section.RequiresReconnect ? "reconnect" : section.HasError ? "error" : "success");
    }

    public void RefreshPreview() =>
        Preview.ApplySnapshot(
            Items.Take(PreviewCount),
            static item => item.Id,
            static item => item.Id,
            static item => item);

    /// <summary>Copies the shared inbox's read state onto each item it knows.</summary>
    public void ApplySharedReadStates()
    {
        string? token = _account.Token;
        if (string.IsNullOrWhiteSpace(token))
        {
            return;
        }

        string accountId = _account.Partition(token);
        foreach (DashboardNotificationItem item in Items)
        {
            if (_inbox.TryGetThreadUnreadState(accountId, item.Id, out bool isUnread))
            {
                item.IsUnread = isUnread;
            }
        }
    }

    private async Task OpenAsync(GitHubNotificationThread notification)
    {
        string? token = await _account.GetValidTokenAsync();
        string accountId = string.IsNullOrWhiteSpace(token) ? string.Empty : _account.Partition(token);
        await _openWorkflow.ExecuteAsync(
            token,
            accountId,
            notification,
            () => _navigator.OpenNotification(notification, "home"),
            ApplySharedReadStates,
            () => _page.NotificationStatusText = DashboardPageText.Get("Dashboard/Notification/MarkReadFailed", "The notification opened, but GitHub could not mark it as read."));
    }

    private DashboardNotificationItem CreateItem(GitHubNotificationThread notification)
    {
        bool isUnread = ResolveUnread(notification);
        return new DashboardNotificationItem
        {
            Id = DashboardItemKeys.Notification(notification),
            Title = string.IsNullOrWhiteSpace(notification.Subject.Title)
                ? DashboardPageText.Get("Dashboard/Notification/FallbackTitle", "GitHub notification")
                : notification.Subject.Title,
            Subtitle = DashboardPageText.NotificationSubtitle(notification),
            MetaText = $"{DashboardPageText.NotificationReason(notification.Reason)} · {RepositoryDisplayFormatter.FormatRelativeUpdate(notification.UpdatedAt)}",
            Glyph = DashboardPageText.NotificationGlyph(notification.Subject.Type),
            IsUnread = isUnread,
            Command = new AsyncRelayCommand(() => OpenAsync(notification))
        };
    }

    /// <summary>
    /// The shared inbox's read state when it knows the thread, otherwise GitHub's.
    /// A refresh reads it before the new snapshot is filed in the inbox.
    /// </summary>
    private bool ResolveUnread(GitHubNotificationThread notification)
    {
        string? token = _account.Token;
        if (!string.IsNullOrWhiteSpace(token) &&
            _inbox.TryGetThreadUnreadState(
                _account.Partition(token),
                DashboardItemKeys.Notification(notification),
                out bool isUnread))
        {
            return isUnread;
        }

        return notification.Unread;
    }

    private bool UpdateItem(DashboardNotificationItem item, GitHubNotificationThread notification)
    {
        DashboardNotificationItem updated = CreateItem(notification);
        bool changed = item.Title != updated.Title ||
            item.Subtitle != updated.Subtitle ||
            item.MetaText != updated.MetaText ||
            item.Glyph != updated.Glyph ||
            item.IsUnread != updated.IsUnread;
        if (!changed)
        {
            return false;
        }

        item.Title = updated.Title;
        item.Subtitle = updated.Subtitle;
        item.MetaText = updated.MetaText;
        item.Glyph = updated.Glyph;
        item.IsUnread = updated.IsUnread;
        return true;
    }
}
