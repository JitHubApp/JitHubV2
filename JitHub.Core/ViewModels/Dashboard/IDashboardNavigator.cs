using JitHub.Core.Models.GitHub.Notifications;
using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.ViewModels.Activities;

namespace JitHub.Core.ViewModels.Dashboard;

/// <summary>
/// The shell actions the Home dashboard asks for.
/// </summary>
public interface IDashboardNavigator
{
    /// <summary>Opens a repository.</summary>
    /// <param name="repository">The repository to open.</param>
    void OpenRepository(GitHubRepository repository);

    /// <summary>Opens the repository page an activity link points to.</summary>
    /// <param name="repository">The repository the link is in.</param>
    /// <param name="target">The link: an issue, pull request, commit or branch.</param>
    void OpenActivityTarget(GitHubRepository repository, ActivityNavigationTarget target);

    /// <summary>Opens a notification's subject.</summary>
    /// <param name="notification">The notification to open.</param>
    /// <param name="source">The page that asked, for telemetry.</param>
    void OpenNotification(GitHubNotificationThread notification, string source);

    /// <summary>Opens the Notifications page.</summary>
    /// <returns>Whether the shell opened it.</returns>
    bool TryOpenNotificationsPage();

    /// <summary>Opens the new repository dialog.</summary>
    /// <returns>Whether the shell opened it.</returns>
    bool TryOpenNewRepositoryModal();

    /// <summary>Moves focus to the shell's search box.</summary>
    void FocusCommandSearch();

    /// <summary>Opens repository management.</summary>
    /// <returns>Whether the shell opened it.</returns>
    bool TryOpenManageRepositories();

    /// <summary>Opens the issues that involve the signed-in user.</summary>
    /// <returns>Whether the shell opened them.</returns>
    bool TryOpenMyIssuesPage();

    /// <summary>Opens the pull requests that involve the signed-in user.</summary>
    /// <returns>Whether the shell opened them.</returns>
    bool TryOpenMyPullRequestsPage();
}
