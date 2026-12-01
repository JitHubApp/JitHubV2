using System;
using System.Threading;
using JitHub.Core.Services.Accounts;
using JitHub.Core.Services.GitHub;

namespace JitHub.Core.Services.Stars;

/// <summary>
/// Starts account work for the star library, until the library is disposed.
/// </summary>
internal sealed class StarLibraryWorkGate
{
    private readonly IAccountWorkQuiescence _accountWork;
    private int _closed;

    public StarLibraryWorkGate(IAccountWorkQuiescence accountWork)
    {
        _accountWork = accountWork;
    }

    public IAccountWorkLease Enter(string userId, CancellationToken cancellationToken) =>
        Volatile.Read(ref _closed) != 0
            ? throw new ObjectDisposedException(nameof(GitHubStarLibraryService))
            : _accountWork.Enter(GitHubAccountPartition.Require(userId), cancellationToken);

    /// <summary>
    /// Stops new work. Returns false if the gate was already closed.
    /// </summary>
    public bool TryClose() => Interlocked.Exchange(ref _closed, 1) == 0;
}
