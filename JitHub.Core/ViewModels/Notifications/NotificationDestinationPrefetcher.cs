using System;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub.Notifications;

namespace JitHub.Core.ViewModels.Notifications;

/// <summary>
/// Starts loading a notification's destination once the pointer rests on its
/// row, so a click can join a request that is already running. Only one row is
/// predicted at a time; a new row cancels a prediction that has not started.
/// </summary>
internal sealed class NotificationDestinationPrefetcher
{
    private static readonly TimeSpan IntentDelay = TimeSpan.FromMilliseconds(150);

    private readonly Func<GitHubNotificationThread, CancellationToken, Task> _prefetch;
    private readonly TimeProvider _timeProvider;
    private readonly object _sync = new();
    private CancellationTokenSource? _cancellation;
    private string _key = string.Empty;
    private Task? _task;
    private bool _fetchStarted;

    public NotificationDestinationPrefetcher(
        Func<GitHubNotificationThread, CancellationToken, Task> prefetch,
        TimeProvider timeProvider)
    {
        _prefetch = prefetch;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Predicts the row, or returns the prediction already made for it. The fetch
    /// starts after the pointer has rested for the intent delay.
    /// </summary>
    public Task PrefetchAsync(NotificationViewItem item)
    {
        CancellationTokenSource prediction;
        CancellationTokenSource? previous;
        Task predictionTask;
        lock (_sync)
        {
            if (string.Equals(_key, item.StableKey, StringComparison.Ordinal) &&
                _task is not null)
            {
                return _task;
            }

            prediction = new CancellationTokenSource();
            previous = _cancellation;
            _cancellation = prediction;
            _key = item.StableKey;
            _fetchStarted = false;
            predictionTask = RunAsync(item, prediction);
            _task = predictionTask;
        }

        TryCancel(previous);
        return predictionTask;
    }

    /// <summary>Forgets the prediction and cancels it if its fetch has not started.</summary>
    public void Cancel()
    {
        CancellationTokenSource? prediction;
        lock (_sync)
        {
            prediction = _cancellation;
            _cancellation = null;
            _key = string.Empty;
            _task = null;
            _fetchStarted = false;
        }

        TryCancel(prediction);
    }

    /// <summary>
    /// Fetches the row's destination now for navigation, joining the prediction's
    /// fetch when it has already started. Failures are ignored.
    /// </summary>
    public async Task PromoteAsync(NotificationViewItem item)
    {
        CancellationTokenSource? pendingPrediction = null;
        Task prefetchTask;
        lock (_sync)
        {
            bool canJoinStartedPrediction =
                string.Equals(_key, item.StableKey, StringComparison.Ordinal) &&
                _fetchStarted &&
                _task is not null;
            if (canJoinStartedPrediction)
            {
                prefetchTask = _task!;
            }
            else
            {
                pendingPrediction = _cancellation;
                _cancellation = null;
                _key = item.StableKey;
                _fetchStarted = true;
                prefetchTask = _prefetch(item.Thread, CancellationToken.None);
                _task = prefetchTask;
            }
        }

        TryCancel(pendingPrediction);
        try
        {
            // Navigation owns this promoted request. It intentionally survives the inbox page
            // unloading so the destination can join the query service's in-flight query immediately.
            await prefetchTask.ConfigureAwait(false);
        }
        catch
        {
            // Prediction is best-effort and must never block or alter navigation state.
        }
    }

    private async Task RunAsync(
        NotificationViewItem item,
        CancellationTokenSource prediction)
    {
        try
        {
            // A short pointer pass is not useful intent and can make a click slower by
            // starting cache persistence immediately before the navigation frame.
            await Task.Delay(IntentDelay, _timeProvider, prediction.Token).ConfigureAwait(false);
            lock (_sync)
            {
                if (!ReferenceEquals(_cancellation, prediction) ||
                    !string.Equals(_key, item.StableKey, StringComparison.Ordinal))
                {
                    return;
                }

                _fetchStarted = true;
            }

            // Once prediction passes the intent threshold, let the request finish. A click can
            // then join the same query-service request even after this page unloads.
            await _prefetch(item.Thread, CancellationToken.None).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The pointer moved on or the page closed before the fetch was worth starting.
        }
        catch
        {
            // Prediction must never alter inbox availability or error state.
        }
        finally
        {
            lock (_sync)
            {
                if (ReferenceEquals(_cancellation, prediction))
                {
                    _cancellation = null;
                }
            }

            prediction.Dispose();
        }
    }

    private static void TryCancel(CancellationTokenSource? source)
    {
        try
        {
            source?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The prediction already finished and disposed its source; there is nothing to cancel.
        }
    }
}
