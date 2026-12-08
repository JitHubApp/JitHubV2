using JitHub.Core.Models.GitHub.Notifications;
using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.Models.Navigation;
using JitHub.Core.ViewModels.Activities;
using JitHub.Core.ViewModels.Dashboard;
using JitHub.WinUI.Models.Navigation;
using JitHub.WinUI.ViewModels.Shell;

namespace JitHub.WinUI.Services.Navigation;

/// <summary>
/// Sends the Home dashboard's open requests to the shell.
/// </summary>
internal sealed class ShellDashboardNavigator : IDashboardNavigator
{
    private readonly ShellPageViewModel _shell;

    public ShellDashboardNavigator(ShellPageViewModel shell)
    {
        _shell = shell;
    }

    public void OpenRepository(GitHubRepository repository) => _shell.OpenRepository(repository);

    public void OpenActivityTarget(GitHubRepository repository, ActivityNavigationTarget target)
    {
        PageNavArg pageArg = target.Kind switch
        {
            ActivityNavigationTargetKind.Issue => new IssueNavArg(repository, target.Number),
            ActivityNavigationTargetKind.PullRequest => new PullRequestPageNavArg(repository, target.Number),
            ActivityNavigationTargetKind.Commit => CommitPageNavArg.CreateWithGitRef(repository, target.Sha),
            _ => CodeViewerNavArg.CreateWithBranch(repository, target.Branch)
        };

        RepoPageType page = target.Kind switch
        {
            ActivityNavigationTargetKind.Issue => RepoPageType.IssuePage,
            ActivityNavigationTargetKind.PullRequest => RepoPageType.PullRequestPage,
            ActivityNavigationTargetKind.Commit => RepoPageType.CommitPage,
            _ => RepoPageType.CodePage
        };

        _shell.OpenRepositoryTarget(repository, page, pageArg);
    }

    public void OpenNotification(GitHubNotificationThread notification, string source) =>
        _shell.OpenNotification(notification, source);

    public bool TryOpenNotificationsPage() => _shell.TryOpenNotificationsPage();

    public bool TryOpenNewRepositoryModal() => _shell.TryOpenNewRepositoryModal();

    public void FocusCommandSearch() => _shell.FocusCommandSearchRequested();

    public bool TryOpenManageRepositories() => _shell.TryOpenManageRepositories();

    public bool TryOpenMyIssuesPage() => _shell.TryOpenMyIssuesPage();

    public bool TryOpenMyPullRequestsPage() => _shell.TryOpenMyPullRequestsPage();
}
