using System;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using JitHub.Core.Models.GitHub.Notifications;

namespace JitHub.Core.ViewModels.Notifications;

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class NotificationViewItem : ObservableObject
{
    public GitHubNotificationThread Thread { get; private set; } = new();

    public string StableKey => Thread.Id;

    public string Title => string.IsNullOrWhiteSpace(Thread.Subject.Title) ? "GitHub notification" : Thread.Subject.Title;

    public string RepositoryText => Thread.Repository.FullName;

    public string TypeText => string.IsNullOrWhiteSpace(Thread.Subject.Type) ? "Thread" : SplitPascalCase(Thread.Subject.Type);

    public string ReasonText => string.IsNullOrWhiteSpace(Thread.Reason)
        ? "Notification"
        : Thread.Reason.Replace('_', ' ');

    public string UpdatedText => FormatTimeAgo(Thread.UpdatedAt);

    public string Glyph => Thread.Subject.Type switch
    {
        "Issue" => "\uE8A5",
        "PullRequest" => "\uE8EE",
        "Commit" => "\uE7C1",
        "Release" => "\uE896",
        "Discussion" => "\uE90A",
        _ => "\uEA8F"
    };

    [ObservableProperty]
    public partial bool IsUnread { get; set; }

    [ObservableProperty]
    public partial bool IsMuted { get; set; }

    [ObservableProperty]
    public partial bool IsSubscribed { get; set; }

    [ObservableProperty]
    public partial bool IsSubscriptionStateKnown { get; set; }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    public bool IsActionEnabled => !IsBusy;

    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(IsActionEnabled));
    }

    public string ReadActionLabel => "Mark as read";

    public string SubscriptionActionLabel => !IsSubscriptionStateKnown
        ? "Manage following"
        : IsSubscribed ? "Unsubscribe from thread" : "Follow thread";

    public string MuteActionLabel => !IsSubscriptionStateKnown
        ? "Manage muting"
        : IsMuted ? "Unmute thread" : "Mute thread";

    public string SubscriptionGlyph => IsSubscribed ? "\uE735" : "\uE734";

    public string AutomationName => $"{Title}, {RepositoryText}, {(IsUnread ? "unread" : "read")}";

    public string ReadAutomationId => $"NotificationRead_{SanitizeAutomationId(StableKey)}";

    public string MuteAutomationId => $"NotificationMute_{SanitizeAutomationId(StableKey)}";

    public string SubscriptionAutomationId => $"NotificationSubscription_{SanitizeAutomationId(StableKey)}";

    public string OpenMenuAutomationId => $"NotificationOpenMenu_{SanitizeAutomationId(StableKey)}";

    public string ReadMenuAutomationId => $"NotificationReadMenu_{SanitizeAutomationId(StableKey)}";

    public string SubscriptionMenuAutomationId => $"NotificationSubscriptionMenu_{SanitizeAutomationId(StableKey)}";

    public string MuteMenuAutomationId => $"NotificationMuteMenu_{SanitizeAutomationId(StableKey)}";

    public ICommand? OpenCommand { get; set; }

    public ICommand? MarkReadCommand { get; set; }

    public ICommand? ToggleMuteCommand { get; set; }

    public ICommand? ToggleSubscriptionCommand { get; set; }

    public bool ApplyThread(GitHubNotificationThread thread)
    {
        bool changed = !HasSameProjection(Thread, thread);
        Thread = thread;
        IsUnread = thread.Unread;
        if (changed)
        {
            NotifyProjectionChanged();
        }

        return changed;
    }

    public static NotificationViewItem Create(GitHubNotificationThread thread)
    {
        NotificationViewItem item = new();
        item.ApplyThread(thread);
        return item;
    }

    public void ApplySubscription(GitHubNotificationSubscription subscription)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        IsSubscribed = subscription.Subscribed;
        IsMuted = subscription.Ignored;
        IsSubscriptionStateKnown = true;
    }

    partial void OnIsUnreadChanged(bool value)
    {
        Thread.Unread = value;
        OnPropertyChanged(nameof(AutomationName));
    }

    partial void OnIsMutedChanged(bool value) => OnPropertyChanged(nameof(MuteActionLabel));

    partial void OnIsSubscribedChanged(bool value)
    {
        OnPropertyChanged(nameof(SubscriptionActionLabel));
        OnPropertyChanged(nameof(SubscriptionGlyph));
    }

    partial void OnIsSubscriptionStateKnownChanged(bool value)
    {
        OnPropertyChanged(nameof(SubscriptionActionLabel));
        OnPropertyChanged(nameof(MuteActionLabel));
    }

    private void NotifyProjectionChanged()
    {
        OnPropertyChanged(nameof(Thread));
        OnPropertyChanged(nameof(StableKey));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(RepositoryText));
        OnPropertyChanged(nameof(TypeText));
        OnPropertyChanged(nameof(ReasonText));
        OnPropertyChanged(nameof(UpdatedText));
        OnPropertyChanged(nameof(Glyph));
        OnPropertyChanged(nameof(AutomationName));
        OnPropertyChanged(nameof(ReadAutomationId));
        OnPropertyChanged(nameof(MuteAutomationId));
        OnPropertyChanged(nameof(SubscriptionAutomationId));
        OnPropertyChanged(nameof(OpenMenuAutomationId));
        OnPropertyChanged(nameof(ReadMenuAutomationId));
        OnPropertyChanged(nameof(SubscriptionMenuAutomationId));
        OnPropertyChanged(nameof(MuteMenuAutomationId));
    }

    private static bool HasSameProjection(GitHubNotificationThread left, GitHubNotificationThread right) =>
        string.Equals(left.Id, right.Id, StringComparison.Ordinal)
        && left.Unread == right.Unread
        && left.UpdatedAt == right.UpdatedAt
        && string.Equals(left.Reason, right.Reason, StringComparison.Ordinal)
        && string.Equals(left.Subject.Title, right.Subject.Title, StringComparison.Ordinal)
        && string.Equals(left.Subject.Type, right.Subject.Type, StringComparison.Ordinal)
        && string.Equals(left.Subject.Url, right.Subject.Url, StringComparison.Ordinal)
        && string.Equals(left.Repository.FullName, right.Repository.FullName, StringComparison.Ordinal);

    private static string SplitPascalCase(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return value;
        }

        return string.Concat(value.Select((character, index) =>
            index > 0 && char.IsUpper(character) ? $" {character}" : character.ToString()));
    }

    private static string FormatTimeAgo(DateTimeOffset? value)
    {
        if (value is null)
        {
            return string.Empty;
        }

        TimeSpan age = DateTimeOffset.Now - value.Value.ToLocalTime();
        if (age.TotalMinutes < 1)
        {
            return "just now";
        }

        if (age.TotalHours < 1)
        {
            return $"{(int)Math.Max(1, age.TotalMinutes)}m ago";
        }

        if (age.TotalDays < 1)
        {
            return $"{(int)Math.Max(1, age.TotalHours)}h ago";
        }

        return age.TotalDays < 30
            ? $"{(int)Math.Max(1, age.TotalDays)}d ago"
            : value.Value.ToLocalTime().ToString("MMM d, yyyy", CultureInfo.CurrentCulture);
    }

    private static string SanitizeAutomationId(string value) =>
        string.Concat(value.Select(character => char.IsLetterOrDigit(character) ? character : '_'));
}
