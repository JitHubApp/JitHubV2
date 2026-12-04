using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.ViewModels.Stars;

namespace JitHub.Core.Tests.TestSupport;

/// <summary>Records the shell actions the Stars page asks for.</summary>
internal sealed class RecordingStarLibraryNavigator : IStarLibraryNavigator
{
    private readonly object _gate = new();
    private readonly List<string> _calls = [];
    private readonly List<CancellationToken> _prefetchTokens = [];

    public IReadOnlyList<string> Calls
    {
        get
        {
            lock (_gate)
            {
                return _calls.ToArray();
            }
        }
    }

    public IReadOnlyList<CancellationToken> PrefetchTokens
    {
        get
        {
            lock (_gate)
            {
                return _prefetchTokens.ToArray();
            }
        }
    }

    public void OpenRepository(GitHubRepository repository) => Record($"OpenRepository {repository.Id}");

    public void OpenUserProfile(string login, string source) => Record($"OpenUserProfile {login} {source}");

    public Task PrefetchRepositoryCodeAsync(GitHubRepository repository, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _calls.Add($"PrefetchRepositoryCode {repository.Id}");
            _prefetchTokens.Add(cancellationToken);
        }

        return Task.CompletedTask;
    }

    private void Record(string call)
    {
        lock (_gate)
        {
            _calls.Add(call);
        }
    }
}
