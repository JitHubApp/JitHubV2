using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub;
using JitHub.Core.Models.GitHub.Gists;
using JitHub.Core.Services.Authentication;
using JitHub.Core.Services.GitHub;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.GitHub.Transport;
using JitHub.Core.Services.Lifecycle;

namespace JitHub.Core.Services.Gists;

/// <summary>
/// Reads and changes the signed-in account's Gists. Shows demo Gists for the
/// public token, and keeps saved changes visible until GitHub shows them.
/// </summary>
public sealed class GitHubGistQueryService : IGitHubGistQueryService
{
    private readonly IGitHubQueryService _queryService;
    private readonly IGistMutationJournal _mutationJournal;
    private readonly GistCachePageIndexStore _pageIndex;
    private readonly GistCachedLibraryReader _cachedLibrary;
    private readonly GistLibraryPageCollector _pageCollector = new();
    private readonly GistMutationReconciler _reconciler;
    private readonly GistMutationClient _mutations;
    private readonly GistMutationRecovery _recovery;
    private readonly GistRawFileReader _rawFiles;
    private readonly GistPreviewLibrary _preview = new();

    public GitHubGistQueryService(
        IGitHubQueryService queryService,
        IGitHubRequestQueue requestQueue,
        IGitHubCacheStore cacheStore)
        : this(
            queryService,
            requestQueue,
            cacheStore,
            GistHttpClientFactory.CreateDefault(),
            mutationJournal: NullGistMutationJournal.Instance,
            validateDnsBeforeRequest: false)
    {
    }

    public GitHubGistQueryService(
        IGitHubQueryService queryService,
        IGitHubRequestQueue requestQueue,
        IGitHubCacheStore cacheStore,
        IGistMutationJournal mutationJournal)
        : this(
            queryService,
            requestQueue,
            cacheStore,
            GistHttpClientFactory.CreateDefault(),
            mutationJournal: mutationJournal,
            validateDnsBeforeRequest: false)
    {
    }

    public GitHubGistQueryService(
        IGitHubQueryService queryService,
        IGitHubRequestQueue requestQueue,
        IGitHubCacheStore cacheStore,
        IGistMutationJournal mutationJournal,
        IApplicationTaskCoordinator taskCoordinator)
        : this(
            queryService,
            requestQueue,
            cacheStore,
            GistHttpClientFactory.CreateDefault(),
            mutationJournal: mutationJournal,
            validateDnsBeforeRequest: false,
            taskCoordinator: taskCoordinator)
    {
    }

    internal GitHubGistQueryService(
        IGitHubQueryService queryService,
        IGitHubRequestQueue requestQueue,
        IGitHubCacheStore cacheStore,
        HttpClient httpClient,
        Func<string, CancellationToken, Task<IPAddress[]>>? hostAddressResolver = null,
        TimeSpan? rawFileTtl = null,
        bool validateDnsBeforeRequest = true,
        IGistMutationJournal? mutationJournal = null,
        IApplicationTaskCoordinator? taskCoordinator = null)
    {
        _queryService = queryService;
        _mutationJournal = mutationJournal ?? NullGistMutationJournal.Instance;
        httpClient.BaseAddress ??= new Uri("https://api.github.com/");
        _pageIndex = new GistCachePageIndexStore(cacheStore);
        _cachedLibrary = new GistCachedLibraryReader(cacheStore, _pageIndex, _mutationJournal);
        _reconciler = new GistMutationReconciler(queryService, _mutationJournal);
        _mutations = new GistMutationClient(requestQueue, httpClient);
        _recovery = new GistMutationRecovery(queryService, cacheStore, _mutationJournal);
        _rawFiles = new GistRawFileReader(
            requestQueue,
            cacheStore,
            new GistRawFileDownloader(
                httpClient,
                hostAddressResolver ?? GistHttpClientFactory.ResolveHostAddressesAsync,
                validateDnsBeforeRequest),
            taskCoordinator ?? new ApplicationTaskCoordinator(),
            rawFileTtl);
    }

    public async Task<GistCachedLibrarySnapshot> GetCachedLibraryAsync(
        string accessToken,
        string userId,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        if (GitHubAuthenticationConstants.IsPublicAccessToken(accessToken))
        {
            return new GistCachedLibrarySnapshot([], 0, IsComplete: false, CacheState.Miss);
        }

        string partition = GitHubAccountPartition.Resolve(accessToken, userId);
        int normalizedPageSize = Math.Clamp(pageSize, 1, 100);
        return await _cachedLibrary.ReadAsync(
            accessToken,
            partition,
            normalizedPageSize,
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<CachedResult<GitHubGist[]>> GetPageAsync(
        string accessToken,
        string userId,
        int page,
        int pageSize,
        QueryFetchPolicy fetchPolicy = QueryFetchPolicy.StaleFirst,
        GitHubRequestPriority priority = GitHubRequestPriority.Visible,
        CancellationToken cancellationToken = default)
    {
        int normalizedPage = Math.Max(1, page);
        int normalizedPageSize = Math.Clamp(pageSize, 1, 100);
        if (GitHubAuthenticationConstants.IsPublicAccessToken(accessToken))
        {
            GitHubGist[] preview = _preview.GetPage(normalizedPage, normalizedPageSize);
            DateTimeOffset now = DateTimeOffset.UtcNow;
            return new CachedResult<GitHubGist[]>(preview, CacheState.Fresh, now, now.AddMinutes(5));
        }

        GitHubQuery<GitHubGist[]> query = GistQueries.Page(
            accessToken,
            userId,
            normalizedPage,
            normalizedPageSize,
            priority);
        CachedResult<GitHubGist[]> result = await _queryService.GetAsync(query, fetchPolicy, cancellationToken).ConfigureAwait(false);
        if (result.Value is not { } authoritativePageItems)
        {
            return result;
        }

        await _pageIndex.RecordPageAsync(
            query.UserId,
            normalizedPage,
            normalizedPageSize,
            authoritativePageItems.Length,
            cancellationToken).ConfigureAwait(false);
        IReadOnlyList<GistMutationJournalEntry> mutations = await _mutationJournal.ReadAsync(
            query.UserId,
            cancellationToken).ConfigureAwait(false);
        GitHubGist[] visibleItems = GistMutationOverlay.Apply(
            authoritativePageItems,
            mutations,
            includeCreates: normalizedPage == 1);

        if (fetchPolicy == QueryFetchPolicy.NetworkOnly &&
            _pageCollector.AddPage(query.UserId, normalizedPage, normalizedPageSize, authoritativePageItems) is { } library)
        {
            await _reconciler.ReconcileLibraryAsync(
                query.UserId,
                library,
                mutations,
                cancellationToken).ConfigureAwait(false);
        }

        return result with { Value = visibleItems };
    }

    public async Task<CachedResult<GitHubGist>> GetDetailAsync(
        string accessToken,
        string userId,
        string gistId,
        QueryFetchPolicy fetchPolicy = QueryFetchPolicy.StaleFirst,
        GitHubRequestPriority priority = GitHubRequestPriority.Visible,
        CancellationToken cancellationToken = default)
    {
        string normalizedId = GistRequestValidation.NormalizeGistId(gistId);
        if (GitHubAuthenticationConstants.IsPublicAccessToken(accessToken))
        {
            GitHubGist value = _preview.GetDetail(normalizedId);
            DateTimeOffset now = DateTimeOffset.UtcNow;
            return new CachedResult<GitHubGist>(value, CacheState.Fresh, now, now.AddMinutes(5));
        }

        string partition = GitHubAccountPartition.Resolve(accessToken, userId);
        IReadOnlyList<GistMutationJournalEntry> mutations = await _mutationJournal.ReadAsync(
            partition,
            cancellationToken).ConfigureAwait(false);
        GistMutationJournalEntry? mutation = mutations.LastOrDefault(entry =>
            string.Equals(entry.GistId, normalizedId, StringComparison.Ordinal));
        if (mutation?.Kind == GistMutationKind.Deleted)
        {
            throw new KeyNotFoundException("The Gist was deleted locally and is awaiting GitHub reconciliation.");
        }

        if (mutation?.Gist is { } overlay && fetchPolicy != QueryFetchPolicy.NetworkOnly)
        {
            DateTimeOffset now = DateTimeOffset.UtcNow;
            return new CachedResult<GitHubGist>(
                overlay,
                CacheState.Stale,
                mutation.RecordedAt,
                now,
                IsRefreshInProgress: true);
        }

        GitHubQuery<GitHubGist> query = GistQueries.Detail(accessToken, partition, normalizedId, priority);
        CachedResult<GitHubGist> result = await _queryService.GetAsync(query, fetchPolicy, cancellationToken).ConfigureAwait(false);
        if (result.Value is not { } authoritative || mutation?.Gist is not { } pending)
        {
            return result;
        }

        bool confirmed = fetchPolicy == QueryFetchPolicy.NetworkOnly &&
            await _reconciler.TryConfirmDetailAsync(
                partition,
                normalizedId,
                authoritative,
                pending,
                cancellationToken).ConfigureAwait(false);
        return result with { Value = confirmed ? authoritative : pending };
    }

    public Task<CachedResult<string>> GetRawFileAsync(
        string userId,
        string rawUrl,
        QueryFetchPolicy fetchPolicy = QueryFetchPolicy.StaleFirst,
        GitHubRequestPriority priority = GitHubRequestPriority.Visible,
        CancellationToken cancellationToken = default) =>
        _rawFiles.GetAsync(userId, rawUrl, fetchPolicy, priority, cancellationToken);

    public async Task<string> GetRawFileContentAsync(
        string userId,
        string rawUrl,
        CancellationToken cancellationToken = default)
    {
        CachedResult<string> result = await GetRawFileAsync(
            userId,
            rawUrl,
            QueryFetchPolicy.StaleFirst,
            GitHubRequestPriority.Visible,
            cancellationToken).ConfigureAwait(false);
        return result.Value ?? throw new InvalidDataException("GitHub returned an empty Gist file.");
    }

    public Task DrainBackgroundWorkAsync(CancellationToken cancellationToken = default) =>
        _rawFiles.DrainBackgroundWorkAsync(cancellationToken);

    public async Task<GistMutationResult<GitHubGist>> CreateAsync(
        string accessToken,
        string userId,
        GitHubGistCreateRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        GistRequestValidation.ValidateCreate(request);
        if (GitHubAuthenticationConstants.IsPublicAccessToken(accessToken))
        {
            return new GistMutationResult<GitHubGist>(_preview.Create(request), GistMutationDurability.Durable);
        }

        GitHubGist created = await _mutations.SendJsonAsync(
            accessToken,
            userId,
            HttpMethod.Post,
            "gists",
            JsonContent.Create(request, GitHubJsonSerializerContext.Default.GitHubGistCreateRequest),
            GitHubJsonSerializerContext.Default.GitHubGist,
            "create",
            cancellationToken);
        string partition = GitHubAccountPartition.Resolve(accessToken, userId);
        GistMutationDurability durability = await _recovery.RecordUpsertAsync(
            accessToken,
            partition,
            created.Id,
            created,
            isCreate: true).ConfigureAwait(false);
        return new GistMutationResult<GitHubGist>(created, durability);
    }

    public async Task<GistMutationResult<GitHubGist>> UpdateAsync(
        string accessToken,
        string userId,
        string gistId,
        GitHubGistUpdateRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        string normalizedId = GistRequestValidation.NormalizeGistId(gistId);
        GistRequestValidation.ValidateUpdate(request);
        if (GitHubAuthenticationConstants.IsPublicAccessToken(accessToken))
        {
            return new GistMutationResult<GitHubGist>(_preview.Update(normalizedId, request), GistMutationDurability.Durable);
        }

        GitHubGist updated = await _mutations.SendJsonAsync(
            accessToken,
            userId,
            HttpMethod.Patch,
            $"gists/{Uri.EscapeDataString(normalizedId)}",
            JsonContent.Create(request, GitHubJsonSerializerContext.Default.GitHubGistUpdateRequest),
            GitHubJsonSerializerContext.Default.GitHubGist,
            $"update-{normalizedId}",
            cancellationToken);
        string partition = GitHubAccountPartition.Resolve(accessToken, userId);
        GistMutationDurability durability = await _recovery.RecordUpsertAsync(
            accessToken,
            partition,
            normalizedId,
            updated,
            isCreate: false).ConfigureAwait(false);
        return new GistMutationResult<GitHubGist>(updated, durability);
    }

    public async Task<GistMutationResult<bool>> DeleteAsync(
        string accessToken,
        string userId,
        string gistId,
        CancellationToken cancellationToken = default)
    {
        string normalizedId = GistRequestValidation.NormalizeGistId(gistId);
        if (GitHubAuthenticationConstants.IsPublicAccessToken(accessToken))
        {
            _preview.Delete(normalizedId);
            return new GistMutationResult<bool>(true, GistMutationDurability.Durable);
        }

        await _mutations.DeleteAsync(accessToken, userId, normalizedId, cancellationToken);
        string partition = GitHubAccountPartition.Resolve(accessToken, userId);
        GistMutationDurability durability = await _recovery.RecordDeleteAsync(partition, normalizedId).ConfigureAwait(false);
        return new GistMutationResult<bool>(true, durability);
    }
}
