using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub.Repositories;

namespace JitHub.Core.ViewModels.Stars;

/// <summary>
/// The shell actions the Stars page asks for.
/// </summary>
public interface IStarLibraryNavigator
{
    /// <summary>Opens a repository.</summary>
    /// <param name="repository">The repository to open.</param>
    void OpenRepository(GitHubRepository repository);

    /// <summary>Opens a user's profile.</summary>
    /// <param name="login">The user's login.</param>
    /// <param name="source">The page that asked, for telemetry.</param>
    void OpenUserProfile(string login, string source);

    /// <summary>Starts loading a repository's code before the user opens it.</summary>
    /// <param name="repository">The repository to load.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>The work.</returns>
    Task PrefetchRepositoryCodeAsync(GitHubRepository repository, CancellationToken cancellationToken);
}
