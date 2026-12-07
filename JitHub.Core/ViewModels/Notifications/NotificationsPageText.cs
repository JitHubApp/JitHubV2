using JitHub.Core.Services.Me;

namespace JitHub.Core.ViewModels.Notifications;

/// <summary>The Notifications page's messages and count text.</summary>
internal static class NotificationsPageText
{
    public const string SignInRequired = "Sign in to view notifications.";
    public const string LoadFailed = "Notifications could not be loaded.";
    public const string SyncIncomplete = "Sync is incomplete.";
    public const string MoreLoadFailed = "More notifications could not be loaded.";
    public const string BackgroundSyncUnavailable = "Background sync is unavailable.";
    public const string FollowFailed = "The thread following state could not be updated.";
    public const string MuteFailed = "The notification subscription could not be updated.";
    public const string SubscriptionUnavailable = "Thread notification settings are temporarily unavailable.";
    public const string MarkReadFailed = "The notification read state could not be updated.";
    public const string MarkAllReadFailed = "Notifications could not be marked as read.";

    public static string Count(int count) =>
        count == 1 ? "1 notification" : $"{count} notifications";

    /// <summary>
    /// The count line: how many rows are loaded, marked partial unless the list is
    /// complete, and how many of them the search shows when it hides some.
    /// </summary>
    public static string ResultCount(int shown, int loaded, PagedDataCompleteness completeness)
    {
        string loadedScope = completeness == PagedDataCompleteness.Complete
            ? Count(loaded)
            : $"{Count(loaded)} loaded (partial)";
        return shown == loaded
            ? loadedScope
            : $"{shown} shown | {loadedScope}";
    }

    /// <summary>A refresh failure, noting the rows that are still shown.</summary>
    public static string RefreshFailure(int loaded, string detail) =>
        loaded == 0
            ? detail
            : $"Showing {Count(loaded)} already loaded. {detail}";
}
