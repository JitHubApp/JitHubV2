using JitHub.Core.Models.GitHub.Notifications;
using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.ViewModels.Activities;
using JitHub.Core.ViewModels.Dashboard;

namespace JitHub.Core.Tests.TestSupport.Dashboard;

/// <summary>Records what the Home dashboard asks the shell to open.</summary>
internal sealed class RecordingDashboardNavigator : IDashboardNavigator
{
    /// <summary>Gets each request as text, oldest first.</summary>
    public List<string> Calls { get; } = [];

    public List<GitHubRepository> OpenedRepositories { get; } = [];

    public List<(GitHubRepository Repository, ActivityNavigationTarget Target)> ActivityTargets { get; } = [];

    public List<GitHubNotificationThread> OpenedNotifications { get; } = [];

    /// <summary>Gets or sets what each "try" request returns.</summary>
    public bool Accepts { get; set; } = true;

    /// <summary>Gets or sets an exception each quick action and "view all" request throws.</summary>
    public Exception? Failure { get; set; }

    /// <summary>Gets or sets work that runs when a notification opens, so a test can see the state at that moment.</summary>
    public Action? OnOpenNotification { get; set; }

    public void OpenRepository(GitHubRepository repository)
    {
        Calls.Add($"OpenRepository {repository.FullName}");
        OpenedRepositories.Add(repository);
    }

    public void OpenActivityTarget(GitHubRepository repository, ActivityNavigationTarget target)
    {
        Calls.Add($"OpenActivityTarget {repository.FullName} {target.Kind}");
        ActivityTargets.Add((repository, target));
    }

    public void OpenNotification(GitHubNotificationThread notification, string source)
    {
        Calls.Add($"OpenNotification {notification.Id} {source}");
        OpenedNotifications.Add(notification);
        OnOpenNotification?.Invoke();
    }

    public bool TryOpenNotificationsPage() => Try(nameof(TryOpenNotificationsPage));

    public bool TryOpenNewRepositoryModal() => Try(nameof(TryOpenNewRepositoryModal));

    public void FocusCommandSearch() => Try(nameof(FocusCommandSearch));

    public bool TryOpenManageRepositories() => Try(nameof(TryOpenManageRepositories));

    public bool TryOpenMyIssuesPage() => Try(nameof(TryOpenMyIssuesPage));

    public bool TryOpenMyPullRequestsPage() => Try(nameof(TryOpenMyPullRequestsPage));

    private bool Try(string call)
    {
        Calls.Add(call);
        if (Failure is not null)
        {
            throw Failure;
        }

        return Accepts;
    }
}
