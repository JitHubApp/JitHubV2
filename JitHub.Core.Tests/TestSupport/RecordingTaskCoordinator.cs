using JitHub.Core.Services.Lifecycle;

namespace JitHub.Core.Tests.TestSupport;

/// <summary>
/// A task coordinator that holds each task until the test runs it, and records how it ended.
/// </summary>
internal sealed class RecordingTaskCoordinator : IApplicationTaskCoordinator
{
    private readonly object _gate = new();
    private readonly Queue<ScheduledTask> _pending = new();
    private readonly List<string> _scheduled = [];
    private readonly List<string> _outcomes = [];
    private readonly List<CancellationToken> _tokens = [];

    public event EventHandler<ApplicationTaskFailure>? TaskFailed
    {
        add { }
        remove { }
    }

    public int ActiveTaskCount
    {
        get
        {
            lock (_gate)
            {
                return _pending.Count;
            }
        }
    }

    /// <summary>Gets each scheduled task as "name partition", oldest first.</summary>
    public IReadOnlyList<string> Scheduled
    {
        get
        {
            lock (_gate)
            {
                return _scheduled.ToArray();
            }
        }
    }

    /// <summary>Gets how each task that ran ended: "name completed", "name cancelled" or "name failed: Type".</summary>
    public IReadOnlyList<string> Outcomes
    {
        get
        {
            lock (_gate)
            {
                return _outcomes.ToArray();
            }
        }
    }

    /// <summary>Gets the token each scheduled task was given, oldest first.</summary>
    public IReadOnlyList<CancellationToken> Tokens
    {
        get
        {
            lock (_gate)
            {
                return _tokens.ToArray();
            }
        }
    }

    /// <summary>Gets or sets an exception that scheduling throws, as a coordinator that is shutting down would.</summary>
    public Exception? ScheduleFailure { get; set; }

    public Task RunAsync(
        Func<CancellationToken, Task> operation,
        ApplicationTaskOptions options,
        CancellationToken cancellationToken = default)
    {
        if (ScheduleFailure is not null)
        {
            throw ScheduleFailure;
        }

        lock (_gate)
        {
            _pending.Enqueue(new ScheduledTask(operation, options, cancellationToken));
            _scheduled.Add($"{options.Name} {options.AccountPartition}");
            _tokens.Add(cancellationToken);
        }

        return Task.CompletedTask;
    }

    public void ClearRecords()
    {
        lock (_gate)
        {
            _scheduled.Clear();
            _outcomes.Clear();
            _tokens.Clear();
        }
    }

    /// <summary>Drops every waiting task without running it.</summary>
    public void DiscardPending()
    {
        lock (_gate)
        {
            _pending.Clear();
        }
    }

    /// <summary>Starts the oldest waiting task and returns its work without waiting for it.</summary>
    public Task StartNextAsync()
    {
        ScheduledTask task;
        lock (_gate)
        {
            task = _pending.Dequeue();
        }

        return RunAsync(task);
    }

    /// <summary>Runs waiting tasks one at a time, including ones they schedule, until none are left.</summary>
    public async Task RunAllAsync()
    {
        while (true)
        {
            ScheduledTask task;
            lock (_gate)
            {
                if (_pending.Count == 0)
                {
                    return;
                }

                task = _pending.Dequeue();
            }

            await RunAsync(task);
        }
    }

    public Task CancelAccountAsync(string accountPartition, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public void ActivateAccount(string accountPartition)
    {
    }

    public Task<ApplicationTaskShutdownResult> ShutdownAsync(TimeSpan timeout, CancellationToken cancellationToken = default) =>
        Task.FromResult(new ApplicationTaskShutdownResult(true, 0));

    private async Task RunAsync(ScheduledTask task)
    {
        string outcome;
        try
        {
            await task.Operation(task.Token);
            outcome = "completed";
        }
        catch (OperationCanceledException)
        {
            outcome = "cancelled";
        }
        catch (Exception exception)
        {
            outcome = "failed: " + exception.GetType().Name;
        }

        lock (_gate)
        {
            _outcomes.Add($"{task.Options.Name} {outcome}");
        }
    }

    private sealed record ScheduledTask(
        Func<CancellationToken, Task> Operation,
        ApplicationTaskOptions Options,
        CancellationToken Token);
}
