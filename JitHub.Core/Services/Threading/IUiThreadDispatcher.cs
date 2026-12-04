using System;

namespace JitHub.Core.Services.Threading;

/// <summary>
/// The UI thread a view model was created on.
/// </summary>
public interface IUiThreadDispatcher
{
    /// <summary>Queues <paramref name="callback"/> on the UI thread.</summary>
    /// <param name="callback">The work to run on the UI thread.</param>
    /// <returns><see langword="false"/> when the dispatcher rejected the work.</returns>
    bool TryEnqueue(Action callback);
}
