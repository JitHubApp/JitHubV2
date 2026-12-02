using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub.Gists;

namespace JitHub.Core.Services.Gists;

/// <summary>A journal that saves nothing, used when no journal is given.</summary>
internal sealed class NullGistMutationJournal : IGistMutationJournal
{
    public static NullGistMutationJournal Instance { get; } = new();

    public Task<IReadOnlyList<GistMutationJournalEntry>> ReadAsync(
        string accountPartition,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<GistMutationJournalEntry>>([]);

    public Task RecordUpsertAsync(
        string accountPartition,
        string gistId,
        GitHubGist gist,
        bool isCreate,
        CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task RecordDeleteAsync(
        string accountPartition,
        string gistId,
        CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task RemoveAsync(
        string accountPartition,
        string gistId,
        CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task ClearAccountAsync(
        string accountPartition,
        CancellationToken cancellationToken = default) => Task.CompletedTask;
}
