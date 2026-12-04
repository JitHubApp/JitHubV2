using System;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Services.Lifecycle;

namespace JitHub.Core.ViewModels.Stars;

/// <summary>
/// The cancellation scope for the Stars page's work. Closing it cancels the page's
/// background tasks and its pending search.
/// </summary>
/// <remarks>
/// <c>partial</c> only so CsWinRT can generate its ABI projection of IDisposable.
/// </remarks>
internal sealed partial class StarLibraryPageWork : IDisposable
{
    private readonly IApplicationTaskCoordinator _taskCoordinator;
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _searchDelay;

    public StarLibraryPageWork(IApplicationTaskCoordinator taskCoordinator)
    {
        _taskCoordinator = taskCoordinator;
    }

    public bool IsClosed { get; private set; }

    /// <summary>Cancelled when the page closes. Reading it after the page closed throws.</summary>
    public CancellationToken Token => _lifetime.Token;

    /// <summary>Starts coordinated work under an account partition, for the page's lifetime.</summary>
    public void Run(string taskName, string partition, Func<CancellationToken, Task> operation) =>
        _ = _taskCoordinator.RunAsync(
            operation,
            new ApplicationTaskOptions(taskName, partition),
            _lifetime.Token);

    /// <summary>Cancels the previous search wait and returns the token for a new one.</summary>
    public CancellationToken RestartSearchDelay()
    {
        _searchDelay?.Cancel();
        _searchDelay?.Dispose();
        _searchDelay = new CancellationTokenSource();
        return _searchDelay.Token;
    }

    public void Dispose()
    {
        if (IsClosed)
        {
            return;
        }

        IsClosed = true;
        _lifetime.Cancel();
        _searchDelay?.Cancel();
        _searchDelay?.Dispose();
        _lifetime.Dispose();
    }
}
