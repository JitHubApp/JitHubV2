using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.GitHub.Transport;

namespace JitHub.Core.Tests.TestSupport;

/// <summary>Records each request and runs its work straight away.</summary>
internal sealed class RecordingGitHubRequestQueue : IGitHubRequestQueue
{
    private readonly object _gate = new();
    private readonly List<RecordedQueueRequest> _requests = [];

    public IReadOnlyList<RecordedQueueRequest> Requests
    {
        get
        {
            lock (_gate)
            {
                return _requests.ToArray();
            }
        }
    }

    public Task<T> EnqueueAsync<T>(
        string dedupeKey,
        GitHubRequestPriority priority,
        Func<CancellationToken, Task<T>> work,
        CancellationToken cancellationToken = default) =>
        Run(accountPartition: null, dedupeKey, priority, work, cancellationToken);

    public Task<T> EnqueueForAccountAsync<T>(
        string accountPartition,
        string dedupeKey,
        GitHubRequestPriority priority,
        Func<CancellationToken, Task<T>> work,
        CancellationToken cancellationToken = default) =>
        Run(accountPartition, dedupeKey, priority, work, cancellationToken);

    private Task<T> Run<T>(
        string? accountPartition,
        string dedupeKey,
        GitHubRequestPriority priority,
        Func<CancellationToken, Task<T>> work,
        CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _requests.Add(new RecordedQueueRequest(accountPartition, dedupeKey, priority));
        }

        return work(cancellationToken);
    }
}
