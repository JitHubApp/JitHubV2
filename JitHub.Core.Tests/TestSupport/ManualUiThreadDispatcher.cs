using JitHub.Core.Services.Threading;

namespace JitHub.Core.Tests.TestSupport;

/// <summary>A UI thread that holds queued work until the test runs it.</summary>
internal sealed class ManualUiThreadDispatcher : IUiThreadDispatcher
{
    private readonly object _gate = new();
    private readonly Queue<Action> _pending = new();

    /// <summary>Gets or sets whether the dispatcher accepts work.</summary>
    public bool Accepts { get; set; } = true;

    public int PendingCount
    {
        get
        {
            lock (_gate)
            {
                return _pending.Count;
            }
        }
    }

    public bool TryEnqueue(Action callback)
    {
        if (!Accepts)
        {
            return false;
        }

        lock (_gate)
        {
            _pending.Enqueue(callback);
        }

        return true;
    }

    public void RunPending()
    {
        while (true)
        {
            Action callback;
            lock (_gate)
            {
                if (_pending.Count == 0)
                {
                    return;
                }

                callback = _pending.Dequeue();
            }

            callback();
        }
    }
}
