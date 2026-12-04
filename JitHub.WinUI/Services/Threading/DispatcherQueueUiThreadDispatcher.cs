using System;
using JitHub.Core.Services.Threading;
using Microsoft.UI.Dispatching;

namespace JitHub.WinUI.Services.Threading;

/// <summary>
/// Adapts a WinUI <see cref="DispatcherQueue"/> to <see cref="IUiThreadDispatcher"/>.
/// </summary>
internal sealed class DispatcherQueueUiThreadDispatcher : IUiThreadDispatcher
{
    private readonly DispatcherQueue _dispatcherQueue;

    private DispatcherQueueUiThreadDispatcher(DispatcherQueue dispatcherQueue)
    {
        _dispatcherQueue = dispatcherQueue;
    }

    /// <summary>
    /// Wraps the dispatcher queue of the calling thread. View models resolve this
    /// while their page is being created, so it is the page's UI thread.
    /// </summary>
    /// <returns>The adapter for the calling thread's queue.</returns>
    public static IUiThreadDispatcher ForCurrentThread() =>
        new DispatcherQueueUiThreadDispatcher(DispatcherQueue.GetForCurrentThread());

    public bool TryEnqueue(Action callback) => _dispatcherQueue.TryEnqueue(() => callback());
}
