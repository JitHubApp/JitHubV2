using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub.Gists;
using JitHub.Core.Services.GitHub;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.GitHub.Transport;
using JitHub.Core.Services.Telemetry;

namespace JitHub.Core.Services.Gists;

/// <summary>
/// Saves a change GitHub has accepted, so it stays visible until GitHub's
/// lists catch up. If it can't be saved, clears the saved copies it would
/// contradict. Neither step fails the change.
/// </summary>
internal sealed class GistMutationRecovery
{
    private static readonly TimeSpan LocalDurabilityOperationTimeout = TimeSpan.FromSeconds(5);
    private readonly IGitHubQueryService _queryService;
    private readonly IGitHubCacheStore _cacheStore;
    private readonly IGistMutationJournal _mutationJournal;

    public GistMutationRecovery(
        IGitHubQueryService queryService,
        IGitHubCacheStore cacheStore,
        IGistMutationJournal mutationJournal)
    {
        _queryService = queryService;
        _cacheStore = cacheStore;
        _mutationJournal = mutationJournal;
    }

    /// <summary>Saves a new or edited Gist, then also saves it as the Gist's cached copy.</summary>
    public async Task<GistMutationDurability> RecordUpsertAsync(
        string accessToken,
        string partition,
        string gistId,
        GitHubGist gist,
        bool isCreate)
    {
        bool isDurable = await TryPersistAsync(
            token => _mutationJournal.RecordUpsertAsync(
                partition,
                gistId,
                gist,
                isCreate,
                token),
            partition,
            gistId).ConfigureAwait(false);
        if (isDurable)
        {
            await TryWriteDetailAsync(accessToken, partition, gistId, gist).ConfigureAwait(false);
        }

        return ToDurability(isDurable);
    }

    public async Task<GistMutationDurability> RecordDeleteAsync(string partition, string gistId)
    {
        bool isDurable = await TryPersistAsync(
            token => _mutationJournal.RecordDeleteAsync(partition, gistId, token),
            partition,
            gistId).ConfigureAwait(false);
        return ToDurability(isDurable);
    }

    private static GistMutationDurability ToDurability(bool isDurable) =>
        isDurable ? GistMutationDurability.Durable : GistMutationDurability.Degraded;

    private async Task<bool> TryPersistAsync(
        Func<CancellationToken, Task> writeJournal,
        string partition,
        string gistId)
    {
        try
        {
            using CancellationTokenSource durabilityTimeout = new(LocalDurabilityOperationTimeout);
            await writeJournal(durabilityTimeout.Token).ConfigureAwait(false);
            return true;
        }
        catch (Exception exception)
        {
            HandledFailureReporter.Report(exception, "gists-mutation-recovery-persistence");
            await TryInvalidateCachesAsync(partition, gistId).ConfigureAwait(false);
            return false;
        }
    }

    private async Task TryInvalidateCachesAsync(string partition, string gistId)
    {
        try
        {
            using CancellationTokenSource invalidationTimeout = new(LocalDurabilityOperationTimeout);
            await _queryService.InvalidateTagsAsync(
                partition,
                (string[])
                [
                    GistCacheTagPolicy.List(partition),
                    GistCacheTagPolicy.ListIndex(partition),
                    GistCacheTagPolicy.Detail(partition, gistId)
                ],
                invalidationTimeout.Token).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            HandledFailureReporter.Report(exception, "gists-mutation-cache-invalidation");
        }
    }

    private async Task TryWriteDetailAsync(
        string accessToken,
        string partition,
        string gistId,
        GitHubGist gist)
    {
        using CancellationTokenSource cacheWriteTimeout = new(LocalDurabilityOperationTimeout);
        try
        {
            DateTimeOffset now = DateTimeOffset.UtcNow;
            GitHubQuery<GitHubGist> query = GistQueries.Detail(
                accessToken,
                partition,
                gistId,
                GitHubRequestPriority.Visible);
            await _cacheStore.PutAsync(
                query,
                new GitHubRestResponse<GitHubGist>(
                    HttpStatusCode.OK,
                    gist,
                    IsNotModified: false,
                    ETag: null,
                    LastModified: null,
                    Link: null,
                    RateLimitRemaining: null,
                    RateLimitReset: null,
                    RetryAfter: null,
                    FetchedAt: now),
                cacheWriteTimeout.Token).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            HandledFailureReporter.Report(exception, "gists-mutation-cache-write-through");
        }
    }
}
