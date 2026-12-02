using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Services.GitHub;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.GitHub.Transport;

namespace JitHub.Core.Tests.TestSupport;

/// <summary>
/// Keeps cache entries in memory, keyed by account and path, and records each
/// read and write. A test can seed entries and make writes fail.
/// </summary>
internal sealed class MemoryGitHubCacheStore : IGitHubCacheStore
{
    private readonly object _gate = new();
    private readonly Dictionary<(string UserId, string RelativePath), Entry> _entries = [];
    private readonly List<string> _reads = [];
    private readonly List<RecordedCacheWrite> _writes = [];
    private int _revalidationCount;

    /// <summary>Returns an exception to make a write fail, or null to let it succeed.</summary>
    public Func<RecordedCacheWrite, Exception?> FailWrite { get; set; } = static _ => null;

    /// <summary>The path of each read, in order.</summary>
    public IReadOnlyList<string> Reads
    {
        get
        {
            lock (_gate)
            {
                return _reads.ToArray();
            }
        }
    }

    /// <summary>Each write, in order, including writes that failed.</summary>
    public IReadOnlyList<RecordedCacheWrite> Writes
    {
        get
        {
            lock (_gate)
            {
                return _writes.ToArray();
            }
        }
    }

    public int RevalidationCount => Volatile.Read(ref _revalidationCount);

    public void Seed(
        string userId,
        string relativePath,
        object? value,
        CacheState cacheState = CacheState.Fresh,
        string? eTag = null,
        DateTimeOffset? lastModified = null)
    {
        lock (_gate)
        {
            _entries[(userId, relativePath)] = new Entry(
                value,
                cacheState,
                DateTimeOffset.UnixEpoch,
                eTag,
                lastModified,
                []);
        }
    }

    public bool TryGetValue(string userId, string relativePath, out object? value)
    {
        lock (_gate)
        {
            bool found = _entries.TryGetValue((userId, relativePath), out Entry? entry);
            value = entry?.Value;
            return found;
        }
    }

    public void Remove(string userId, string relativePath)
    {
        lock (_gate)
        {
            _entries.Remove((userId, relativePath));
        }
    }

    public Task<CachedResult<T>?> TryGetAsync<T>(GitHubQuery<T> query, CancellationToken cancellationToken = default)
        where T : class
    {
        lock (_gate)
        {
            _reads.Add(query.RelativePath);
            if (!_entries.TryGetValue((query.UserId, query.RelativePath), out Entry? entry))
            {
                return Task.FromResult<CachedResult<T>?>(null);
            }

            return Task.FromResult<CachedResult<T>?>(new CachedResult<T>(
                (T?)entry.Value,
                entry.CacheState,
                entry.FetchedAt,
                entry.FetchedAt.Add(query.Ttl),
                ETag: entry.ETag,
                LastModified: entry.LastModified));
        }
    }

    public Task PutAsync<T>(
        GitHubQuery<T> query,
        GitHubRestResponse<T> response,
        CancellationToken cancellationToken = default)
        where T : class
    {
        RecordedCacheWrite write = new(
            query.AccessToken,
            query.UserId,
            query.RelativePath,
            query.ResourceKind,
            query.Ttl,
            query.Tags?.ToArray() ?? [],
            query.Priority,
            response.Payload,
            response.ETag,
            response.LastModified);
        lock (_gate)
        {
            _writes.Add(write);
        }

        if (FailWrite(write) is { } failure)
        {
            return Task.FromException(failure);
        }

        lock (_gate)
        {
            _entries[(query.UserId, query.RelativePath)] = new Entry(
                response.Payload,
                CacheState.Fresh,
                response.FetchedAt,
                response.ETag,
                response.LastModified,
                write.Tags);
        }

        return Task.CompletedTask;
    }

    public Task MarkRevalidatedAsync<T>(
        GitHubQuery<T> query,
        GitHubRestResponse<T> response,
        CancellationToken cancellationToken = default)
        where T : class
    {
        Interlocked.Increment(ref _revalidationCount);
        lock (_gate)
        {
            if (_entries.TryGetValue((query.UserId, query.RelativePath), out Entry? entry))
            {
                _entries[(query.UserId, query.RelativePath)] = entry with
                {
                    CacheState = CacheState.Fresh,
                    FetchedAt = response.FetchedAt
                };
            }
        }

        return Task.CompletedTask;
    }

    public Task InvalidateAsync(string cacheKey, CancellationToken cancellationToken = default) =>
        Task.FromException(new NotSupportedException("This fake only supports tag invalidation."));

    public Task InvalidateTagsAsync(IReadOnlyCollection<string> tags, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            foreach ((string, string) key in _entries
                .Where(pair => pair.Value.Tags.Any(tags.Contains))
                .Select(static pair => pair.Key)
                .ToArray())
            {
                _entries.Remove(key);
            }
        }

        return Task.CompletedTask;
    }

    public Task ClearAllAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            _entries.Clear();
        }

        return Task.CompletedTask;
    }

    public Task<long> GetTotalPayloadBytesAsync(CancellationToken cancellationToken = default) => Task.FromResult(0L);

    public Task<long> GetTotalMetadataBytesAsync(CancellationToken cancellationToken = default) => Task.FromResult(0L);

    public Task<int> GetSchemaVersionAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);

    public Task EnforceCapsAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    private sealed record Entry(
        object? Value,
        CacheState CacheState,
        DateTimeOffset FetchedAt,
        string? ETag,
        DateTimeOffset? LastModified,
        IReadOnlyList<string> Tags);
}
