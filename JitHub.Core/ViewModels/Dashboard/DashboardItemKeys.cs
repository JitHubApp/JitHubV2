using System.Globalization;
using JitHub.Core.Models.GitHub.Notifications;
using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.ViewModels.Activities;

namespace JitHub.Core.ViewModels.Dashboard;

/// <summary>The keys that match Home items across refreshes, so items update in place.</summary>
internal static class DashboardItemKeys
{
    /// <summary>
    /// The event id, or the card's type, actor, repository and time when there is none.
    /// </summary>
    public static string Activity(ActivityCardViewModel item) =>
        string.IsNullOrWhiteSpace(item.EventId)
            ? string.Join(':', item.EventType, item.ActorLogin, item.RepoDisplayName, item.TimestampText)
            : item.EventId;

    /// <summary>The full name, or the id when there is no name.</summary>
    public static string Repository(GitHubRepository repository) =>
        !string.IsNullOrWhiteSpace(repository.FullName)
            ? repository.FullName
            : repository.Id.ToString(CultureInfo.InvariantCulture);

    public static string RepositoryCard(DashboardRepositoryCardItem item) => Repository(item.Repository);

    /// <summary>The thread id, or its repository, type and URL when there is none.</summary>
    public static string Notification(GitHubNotificationThread notification) =>
        !string.IsNullOrWhiteSpace(notification.Id)
            ? notification.Id
            : string.Join(':', notification.Repository.FullName, notification.Subject.Type, notification.Subject.Url);
}
