using System.Collections.Generic;
using System.Threading;
using JitHub.Core.Services.Notifications;

namespace JitHub.Core.ViewModels.Notifications;

/// <summary>
/// The Notifications page as <see cref="NotificationPageLoader"/> and
/// <see cref="NotificationInboxActions"/> see it: the filter it shows, its rows,
/// and the state they set on it.
/// </summary>
internal interface INotificationsPageProjection
{
    NotificationListFilter SelectedFilter { get; }

    bool IsLoading { get; set; }

    bool HasMore { get; set; }

    bool IsErrorVisible { get; set; }

    bool IsMarkAllReadInProgress { get; set; }

    /// <summary>The rows the page shows now, after the search.</summary>
    IReadOnlyList<NotificationViewItem> Rows { get; }

    /// <summary>Cancelled when the page is disposed; none before it initializes.</summary>
    CancellationToken LifetimeToken { get; }

    /// <summary>Shows the loaded threads that match the search, then updates the count.</summary>
    void ApplyVisibleRows();

    /// <summary>Updates the empty state, the count line and Mark all read.</summary>
    void UpdateEmptyAndCount();

    void ShowError(string message);

    /// <summary>Asks Mark all read to check again whether it can run.</summary>
    void RefreshMarkAllReadAvailability();
}
