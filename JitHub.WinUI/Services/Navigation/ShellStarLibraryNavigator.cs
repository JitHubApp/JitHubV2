using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.ViewModels.Stars;
using JitHub.WinUI.ViewModels.Shell;

namespace JitHub.WinUI.Services.Navigation;

/// <summary>
/// Sends the Stars page's open and prefetch requests to the shell.
/// </summary>
internal sealed class ShellStarLibraryNavigator : IStarLibraryNavigator
{
    private readonly ShellPageViewModel _shell;

    public ShellStarLibraryNavigator(ShellPageViewModel shell)
    {
        _shell = shell;
    }

    public void OpenRepository(GitHubRepository repository) => _shell.OpenRepository(repository);

    public void OpenUserProfile(string login, string source) => _shell.OpenUserProfile(login, source);

    public Task PrefetchRepositoryCodeAsync(GitHubRepository repository, CancellationToken cancellationToken) =>
        _shell.PrefetchRepositoryCodeAsync(repository, cancellationToken);
}
