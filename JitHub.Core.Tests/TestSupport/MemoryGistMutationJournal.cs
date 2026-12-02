using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub.Gists;
using JitHub.Core.Services.Gists;
using JitHub.Core.Services.GitHub;

namespace JitHub.Core.Tests.TestSupport;

/// <summary>
/// Keeps saved Gist changes in memory, with one entry per Gist like the real
/// journal. Each change is recorded one second after the last, starting at the
/// Unix epoch. A test can make any operation fail.
/// </summary>
internal sealed class MemoryGistMutationJournal : IGistMutationJournal
{
    private readonly object _gate = new();
    private readonly List<GistMutationJournalEntry> _entries = [];
    private readonly List<(string Partition, string GistId)> _removals = [];
    private int _clock;
    private int _readCount;

    /// <summary>
    /// Returns an exception to make an operation fail, or null to let it run.
    /// The operations are "read", "upsert", "delete" and "remove".
    /// </summary>
    public Func<string, Exception?> Fail { get; set; } = static _ => null;

    public int ReadCount => Volatile.Read(ref _readCount);

    public IReadOnlyList<(string Partition, string GistId)> Removals
    {
        get
        {
            lock (_gate)
            {
                return _removals.ToArray();
            }
        }
    }

    public IReadOnlyList<GistMutationJournalEntry> Entries(string partition)
    {
        lock (_gate)
        {
            return _entries
                .Where(entry => entry.AccountPartition == partition)
                .OrderBy(static entry => entry.RecordedAt)
                .ToArray();
        }
    }

    public Task<IReadOnlyList<GistMutationJournalEntry>> ReadAsync(
        string accountPartition,
        CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _readCount);
        if (Fail("read") is { } failure)
        {
            return Task.FromException<IReadOnlyList<GistMutationJournalEntry>>(failure);
        }

        return Task.FromResult(Entries(GitHubAccountPartition.Require(accountPartition, nameof(accountPartition))));
    }

    public Task RecordUpsertAsync(
        string accountPartition,
        string gistId,
        GitHubGist gist,
        bool isCreate,
        CancellationToken cancellationToken = default) =>
        Record(
            "upsert",
            accountPartition,
            gistId,
            isCreate ? GistMutationKind.Created : GistMutationKind.Updated,
            gist);

    public Task RecordDeleteAsync(
        string accountPartition,
        string gistId,
        CancellationToken cancellationToken = default) =>
        Record("delete", accountPartition, gistId, GistMutationKind.Deleted, gist: null);

    public Task RemoveAsync(
        string accountPartition,
        string gistId,
        CancellationToken cancellationToken = default)
    {
        if (Fail("remove") is { } failure)
        {
            return Task.FromException(failure);
        }

        lock (_gate)
        {
            _removals.Add((accountPartition, gistId));
            _entries.RemoveAll(entry => entry.AccountPartition == accountPartition && entry.GistId == gistId);
        }

        return Task.CompletedTask;
    }

    public Task ClearAccountAsync(
        string accountPartition,
        CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            _entries.RemoveAll(entry => entry.AccountPartition == accountPartition);
        }

        return Task.CompletedTask;
    }

    private Task Record(
        string operation,
        string accountPartition,
        string gistId,
        GistMutationKind kind,
        GitHubGist? gist)
    {
        if (Fail(operation) is { } failure)
        {
            return Task.FromException(failure);
        }

        string partition = GitHubAccountPartition.Require(accountPartition, nameof(accountPartition));
        lock (_gate)
        {
            _entries.RemoveAll(entry => entry.AccountPartition == partition && entry.GistId == gistId);
            _entries.Add(new GistMutationJournalEntry
            {
                AccountPartition = partition,
                GistId = gistId,
                Kind = kind,
                Gist = gist,
                RecordedAt = DateTimeOffset.UnixEpoch.AddSeconds(++_clock)
            });
        }

        return Task.CompletedTask;
    }
}
