using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Services.Telemetry;

namespace JitHub.Core.ViewModels.Gists;

/// <summary>
/// The Gists page's running work and the cancellation sources that stop it. Each
/// <see cref="GistOperation"/> has one current source; replacing it cancels the old one, which
/// is disposed once its work ends. Every source links to the page's lifetime.
/// </summary>
internal sealed class GistBackgroundWork
{
    private readonly object _gate = new();
    private readonly HashSet<Task> _tasks = [];
    private readonly Dictionary<CancellationTokenSource, Task> _sourceTasks = [];
    private readonly List<CancellationTokenSource> _retiredSources = [];
    private readonly CancellationTokenSource?[] _operations = new CancellationTokenSource?[Enum.GetValues<GistOperation>().Length];
    private CancellationTokenSource? _lifetime;

    /// <summary>Cancelled when the page stops; none before it initializes.</summary>
    public CancellationToken LifetimeToken => _lifetime?.Token ?? default;

    /// <summary>Starts the page's lifetime, linked to the token the page was opened with.</summary>
    public CancellationToken StartLifetime(CancellationToken pageToken)
    {
        _lifetime = CancellationTokenSource.CreateLinkedTokenSource(pageToken);
        return _lifetime.Token;
    }

    /// <summary>
    /// Cancels the current source for <paramref name="operation"/> and returns a new one, linked to
    /// the page's lifetime and to <paramref name="cancellationToken"/>.
    /// </summary>
    public CancellationTokenSource Replace(GistOperation operation, CancellationToken cancellationToken = default)
    {
        CancellationTokenSource? current = _operations[(int)operation];
        if (current is not null)
        {
            current.Cancel();
            bool disposeNow = false;
            lock (_gate)
            {
                if (_sourceTasks.TryGetValue(current, out Task? task) && task.IsCompleted)
                {
                    _sourceTasks.Remove(current);
                    disposeNow = true;
                }
                else
                {
                    _retiredSources.Add(current);
                }
            }

            if (disposeNow)
            {
                current.Dispose();
            }
        }

        CancellationTokenSource replacement = (_lifetime, cancellationToken.CanBeCanceled) switch
        {
            ({ } lifetime, true) => CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, cancellationToken),
            ({ } lifetime, false) => CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token),
            (null, true) => CancellationTokenSource.CreateLinkedTokenSource(cancellationToken),
            _ => new CancellationTokenSource()
        };
        _operations[(int)operation] = replacement;
        return replacement;
    }

    public void Cancel(GistOperation operation) => _operations[(int)operation]?.Cancel();

    /// <summary>Cancels every operation, then the page's lifetime.</summary>
    public void CancelAll()
    {
        foreach (CancellationTokenSource? source in _operations)
        {
            source?.Cancel();
        }

        _lifetime?.Cancel();
    }

    /// <summary>
    /// Tracks <paramref name="task"/> until it ends and reports its failures. When it ends, a
    /// <paramref name="source"/> that is no longer current is disposed.
    /// </summary>
    public void Track(Task task, CancellationTokenSource? source = null)
    {
        Task observedTask = ObserveAsync(task, source);
        lock (_gate)
        {
            _tasks.RemoveWhere(static candidate => candidate.IsCompleted);
            _tasks.Add(observedTask);
            if (source is not null)
            {
                _sourceTasks[source] = observedTask;
            }
        }
    }

    /// <summary>
    /// Waits until the tracked work and <paramref name="untrackedWork"/> have ended, including
    /// work tracked while it waits.
    /// </summary>
    public async Task WaitForIdleAsync(IEnumerable<Task?> untrackedWork, CancellationToken cancellationToken)
    {
        Task[] untracked = untrackedWork.OfType<Task>().ToArray();
        while (true)
        {
            Task[] tracked;
            lock (_gate)
            {
                tracked = _tasks.Where(static task => !task.IsCompleted).ToArray();
            }

            Task[] pending = tracked
                .Concat(untracked.Where(static task => !task.IsCompleted))
                .Distinct()
                .ToArray();
            if (pending.Length == 0)
            {
                break;
            }

            try
            {
                await Task.WhenAll(pending).WaitAsync(cancellationToken);
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
                // The work was cancelled or already reported its own failure. Stopping only
                // needs it to have ended.
            }

            untracked = [];
        }
    }

    /// <summary>Disposes every source, current or retired, after the work has ended.</summary>
    public void DisposeSources()
    {
        CancellationTokenSource?[] active = [.. _operations, _lifetime];
        CancellationTokenSource[] trackedSources;
        CancellationTokenSource[] retiredSources;
        lock (_gate)
        {
            trackedSources = _sourceTasks.Keys.ToArray();
            retiredSources = _retiredSources.ToArray();
            _sourceTasks.Clear();
            _retiredSources.Clear();
            _tasks.RemoveWhere(static task => task.IsCompleted);
        }

        foreach (CancellationTokenSource source in active
            .OfType<CancellationTokenSource>()
            .Concat(retiredSources)
            .Concat(trackedSources)
            .Distinct())
        {
            source.Dispose();
        }

        Array.Clear(_operations);
        _lifetime = null;
    }

    private async Task ObserveAsync(Task task, CancellationTokenSource? source)
    {
        try
        {
            await task.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Cancellation is how replaced or stopped work ends.
        }
        catch (Exception ex)
        {
            HandledFailureReporter.Report(ex, "gists-background-operation");
        }
        finally
        {
            CancellationTokenSource? disposeSource = null;
            lock (_gate)
            {
                if (source is not null && !IsCurrent(source))
                {
                    _sourceTasks.Remove(source);
                    _retiredSources.Remove(source);
                    disposeSource = source;
                }

                _tasks.RemoveWhere(static candidate => candidate.IsCompleted);
            }

            disposeSource?.Dispose();
        }
    }

    private bool IsCurrent(CancellationTokenSource source) =>
        ReferenceEquals(source, _lifetime) ||
        _operations.Any(current => ReferenceEquals(current, source));
}
