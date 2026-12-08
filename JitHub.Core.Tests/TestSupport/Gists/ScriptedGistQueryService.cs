using JitHub.Core.Models.GitHub.Gists;
using JitHub.Core.Services.Gists;
using JitHub.Core.Services.GitHub.Caching;

namespace JitHub.Core.Tests.TestSupport.Gists;

/// <summary>
/// A Gist query service whose cache, pages, details, raw files and mutations come from the test.
/// It records every request and can block or fail each kind of call.
/// </summary>
internal sealed class ScriptedGistQueryService : IGitHubGistQueryService
{
    private readonly object _gate = new();
    private readonly List<GistPageRequest> _pageRequests = [];
    private readonly List<GistDetailRequest> _detailRequests = [];
    private readonly List<GistRawFileRequest> _rawFileRequests = [];
    private readonly List<string> _cachedLibraryRequests = [];
    private readonly List<GitHubGistCreateRequest> _createRequests = [];
    private readonly List<(string GistId, GitHubGistUpdateRequest Request)> _updateRequests = [];
    private readonly List<string> _deleteRequests = [];

    public TaskCompletionSource SynchronizationStarted { get; } = NewSignal();

    public TaskCompletionSource SynchronizationCompleted { get; } = NewSignal();

    public TaskCompletionSource SynchronizationFailed { get; } = NewSignal();

    public TaskCompletionSource DetailRefreshStarted { get; } = NewSignal();

    /// <summary>Gets the signal a network detail request waits for. Complete it to let the refresh finish.</summary>
    public TaskCompletionSource ReleaseDetailRefresh { get; } = NewSignal();

    public TaskCompletionSource RawRefreshStarted { get; } = NewSignal();

    /// <summary>Gets the signal a network raw file request waits for. Complete it to let the refresh finish.</summary>
    public TaskCompletionSource ReleaseRawRefresh { get; } = NewSignal();

    public TaskCompletionSource MutationStarted { get; } = NewSignal();

    /// <summary>Gets the signal a network detail request sets when it is cancelled.</summary>
    public TaskCompletionSource DetailRefreshCancelled { get; } = NewSignal();

    /// <summary>Gets the signal a network raw file request sets when it is cancelled.</summary>
    public TaskCompletionSource RawRefreshCancelled { get; } = NewSignal();

    /// <summary>
    /// Gets or sets a signal a cancelled network raw file request waits for before it ends. Null means it
    /// ends at once, inside the cancelling call. Set it to end the request later, the way the app's UI thread
    /// runs the load's continuation only after the code that cancelled it has returned.
    /// </summary>
    public TaskCompletionSource? RawCancellationGate { get; set; }

    /// <summary>Gets or sets a signal the cached library request waits for. Null means it answers at once.</summary>
    public TaskCompletionSource? CachedLibraryGate { get; set; }

    public bool FailCachedLibrary { get; set; }

    /// <summary>Gets the cancellation token of the latest network page request.</summary>
    public CancellationToken LastSynchronizationToken { get; private set; }

    /// <summary>Gets the cancellation token of the latest network detail request.</summary>
    public CancellationToken LastDetailRefreshToken { get; private set; }

    /// <summary>Gets the cancellation token of the latest network raw file request.</summary>
    public CancellationToken LastRawRefreshToken { get; private set; }

    public bool SynchronizationCancellationObserved { get; private set; }

    public bool MutationCancellationObserved { get; private set; }

    /// <summary>Gets or sets whether network page requests wait until they are cancelled.</summary>
    public bool BlockSynchronization { get; set; }

    /// <summary>Gets or sets whether create and delete wait until they are cancelled.</summary>
    public bool BlockMutation { get; set; }

    /// <summary>Gets or sets whether every network call fails as if the device were offline.</summary>
    public bool Offline { get; set; }

    /// <summary>Gets or sets the cached library each account partition returns when it isn't in <see cref="CachedLibraries"/>.</summary>
    public GistCachedLibrarySnapshot CachedLibrary { get; set; } = new([], 0, false, CacheState.Miss);

    /// <summary>Gets the cached library for each account partition.</summary>
    public Dictionary<string, GistCachedLibrarySnapshot> CachedLibraries { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets or sets the gists every page returns unless <see cref="SynchronizationPage"/> says otherwise.</summary>
    public GitHubGist[] SynchronizationItems { get; set; } = [];

    /// <summary>Gets or sets the gists a network page returns, by page number. Null means <see cref="SynchronizationItems"/>.</summary>
    public Func<int, GitHubGist[]>? SynchronizationPage { get; set; }

    /// <summary>Gets or sets the cache state the first visible page reports.</summary>
    public CacheState FirstPageCacheState { get; set; } = CacheState.Fresh;

    public bool FailFirstPage { get; set; }

    public bool FailSynchronization { get; set; }

    public GitHubGist? CachedDetail { get; set; }

    public GitHubGist? FreshDetail { get; set; }

    /// <summary>Gets or sets whether a cached detail is fresh, so no network refresh follows it.</summary>
    public bool CachedDetailIsFresh { get; set; }

    public bool FailDetail { get; set; }

    public string CachedRawContent { get; set; } = "cached";

    public string FreshRawContent { get; set; } = "fresh";

    /// <summary>Gets or sets whether cached raw content is fresh, so no network refresh follows it.</summary>
    public bool CachedRawIsFresh { get; set; }

    public bool FailRawFile { get; set; }

    public GistMutationDurability MutationDurability { get; set; } = GistMutationDurability.Durable;

    /// <summary>Gets or sets whether create, update and delete fail before GitHub commits anything.</summary>
    public bool FailMutation { get; set; }

    /// <summary>Gets or sets work that runs after GitHub commits a mutation and before the result returns.</summary>
    public Action? AfterRemoteSuccess { get; set; }

    /// <summary>Gets or sets the gist an update returns. Null means a gist described "Updated remotely".</summary>
    public Func<string, GitHubGistUpdateRequest, GitHubGist>? UpdatedGist { get; set; }

    public int DrainCalls { get; private set; }

    public int CreateCalls { get; private set; }

    public int UpdateCalls { get; private set; }

    public int DeleteCalls { get; private set; }

    public IReadOnlyList<GistPageRequest> PageRequests => Snapshot(_pageRequests);

    public IReadOnlyList<GistDetailRequest> DetailRequests => Snapshot(_detailRequests);

    public IReadOnlyList<GistRawFileRequest> RawFileRequests => Snapshot(_rawFileRequests);

    /// <summary>Gets the account partition of each cached library request, oldest first.</summary>
    public IReadOnlyList<string> CachedLibraryRequests => Snapshot(_cachedLibraryRequests);

    public IReadOnlyList<GitHubGistCreateRequest> CreateRequests => Snapshot(_createRequests);

    public IReadOnlyList<(string GistId, GitHubGistUpdateRequest Request)> UpdateRequests => Snapshot(_updateRequests);

    public IReadOnlyList<string> DeleteRequests => Snapshot(_deleteRequests);

    public async Task<GistCachedLibrarySnapshot> GetCachedLibraryAsync(
        string accessToken,
        string userId,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        Record(_cachedLibraryRequests, userId);
        if (CachedLibraryGate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken);
        }

        if (FailCachedLibrary)
        {
            throw new IOException("Injected cache failure.");
        }

        return CachedLibraries.TryGetValue(userId, out GistCachedLibrarySnapshot? snapshot)
            ? snapshot
            : CachedLibrary;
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
        Record(_pageRequests, new GistPageRequest(userId, page, pageSize, fetchPolicy, priority));
        ThrowIfOffline();
        DateTimeOffset now = DateTimeOffset.UtcNow;
        if (fetchPolicy != QueryFetchPolicy.NetworkOnly)
        {
            if (FailFirstPage)
            {
                throw new HttpRequestException("Injected first page failure.");
            }

            return new CachedResult<GitHubGist[]>(SynchronizationItems, FirstPageCacheState, now, now.AddMinutes(5));
        }

        LastSynchronizationToken = cancellationToken;
        if (FailSynchronization)
        {
            SynchronizationFailed.TrySetResult();
            throw new InvalidOperationException("Injected reconciliation failure.");
        }

        if (BlockSynchronization)
        {
            SynchronizationStarted.TrySetResult();
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                SynchronizationCancellationObserved = true;
                throw;
            }
        }

        GitHubGist[] items = SynchronizationPage?.Invoke(page) ?? SynchronizationItems;
        if (items.Length < pageSize)
        {
            SynchronizationCompleted.TrySetResult();
        }

        return new CachedResult<GitHubGist[]>(items, CacheState.Fresh, now, now.AddMinutes(5));
    }

    public Task<CachedResult<GitHubGist>> GetDetailAsync(
        string accessToken,
        string userId,
        string gistId,
        QueryFetchPolicy fetchPolicy = QueryFetchPolicy.StaleFirst,
        GitHubRequestPriority priority = GitHubRequestPriority.Visible,
        CancellationToken cancellationToken = default)
    {
        Record(_detailRequests, new GistDetailRequest(userId, gistId, fetchPolicy, priority));
        ThrowIfOffline();
        if (FailDetail)
        {
            throw new HttpRequestException("Injected detail failure.");
        }

        DateTimeOffset now = DateTimeOffset.UtcNow;
        if (fetchPolicy != QueryFetchPolicy.NetworkOnly)
        {
            GitHubGist cached = CachedDetail
                ?? Array.Find(CachedLibrary.Items, gist => string.Equals(gist.Id, gistId, StringComparison.Ordinal))
                ?? GistTestData.Gist(gistId, "Detail");
            return Task.FromResult(CachedDetailIsFresh
                ? new CachedResult<GitHubGist>(cached, CacheState.Fresh, now, now.AddMinutes(5))
                : new CachedResult<GitHubGist>(cached, CacheState.Stale, now.AddMinutes(-10), now.AddMinutes(-1), IsRefreshInProgress: true));
        }

        return RefreshDetailAsync(cancellationToken);
    }

    public Task<CachedResult<string>> GetRawFileAsync(
        string userId,
        string rawUrl,
        QueryFetchPolicy fetchPolicy = QueryFetchPolicy.StaleFirst,
        GitHubRequestPriority priority = GitHubRequestPriority.Visible,
        CancellationToken cancellationToken = default)
    {
        Record(_rawFileRequests, new GistRawFileRequest(userId, rawUrl, fetchPolicy, priority));
        ThrowIfOffline();
        if (FailRawFile)
        {
            throw new HttpRequestException("Injected raw file failure.");
        }

        DateTimeOffset now = DateTimeOffset.UtcNow;
        if (fetchPolicy != QueryFetchPolicy.NetworkOnly)
        {
            return Task.FromResult(CachedRawIsFresh
                ? new CachedResult<string>(CachedRawContent, CacheState.Fresh, now, now.AddMinutes(5))
                : new CachedResult<string>(CachedRawContent, CacheState.Stale, now.AddMinutes(-10), now.AddMinutes(-1), IsRefreshInProgress: true));
        }

        return RefreshRawAsync(cancellationToken);
    }

    public Task<string> GetRawFileContentAsync(string userId, string rawUrl, CancellationToken cancellationToken = default) =>
        Offline
            ? Task.FromException<string>(new HttpRequestException("offline"))
            : Task.FromResult(CachedRawContent);

    public Task DrainBackgroundWorkAsync(CancellationToken cancellationToken = default)
    {
        DrainCalls++;
        return Task.CompletedTask;
    }

    public Task<GistMutationResult<GitHubGist>> CreateAsync(
        string accessToken,
        string userId,
        GitHubGistCreateRequest request,
        CancellationToken cancellationToken = default)
    {
        CreateCalls++;
        Record(_createRequests, request);
        if (BlockMutation)
        {
            return BlockMutationAsync(cancellationToken);
        }

        if (FailMutation)
        {
            return Task.FromException<GistMutationResult<GitHubGist>>(new HttpRequestException("Injected create failure."));
        }

        GistMutationResult<GitHubGist> result = new(GistTestData.Gist("created", request.Description), MutationDurability);
        AfterRemoteSuccess?.Invoke();
        return Task.FromResult(result);
    }

    public Task<GistMutationResult<GitHubGist>> UpdateAsync(
        string accessToken,
        string userId,
        string gistId,
        GitHubGistUpdateRequest request,
        CancellationToken cancellationToken = default)
    {
        UpdateCalls++;
        Record(_updateRequests, (gistId, request));
        if (FailMutation)
        {
            return Task.FromException<GistMutationResult<GitHubGist>>(new HttpRequestException("Injected update failure."));
        }

        GitHubGist updated = UpdatedGist?.Invoke(gistId, request) ?? GistTestData.Gist(gistId, "Updated remotely");
        GistMutationResult<GitHubGist> result = new(updated, MutationDurability);
        AfterRemoteSuccess?.Invoke();
        return Task.FromResult(result);
    }

    public Task<GistMutationResult<bool>> DeleteAsync(
        string accessToken,
        string userId,
        string gistId,
        CancellationToken cancellationToken = default)
    {
        DeleteCalls++;
        Record(_deleteRequests, gistId);
        if (BlockMutation)
        {
            return BlockDeleteAsync(cancellationToken);
        }

        if (FailMutation)
        {
            return Task.FromException<GistMutationResult<bool>>(new HttpRequestException("Injected delete failure."));
        }

        GistMutationResult<bool> result = new(true, MutationDurability);
        AfterRemoteSuccess?.Invoke();
        return Task.FromResult(result);
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private void ThrowIfOffline()
    {
        if (Offline)
        {
            throw new HttpRequestException("offline");
        }
    }

    private void Record<T>(List<T> list, T item)
    {
        lock (_gate)
        {
            list.Add(item);
        }
    }

    private T[] Snapshot<T>(List<T> list)
    {
        lock (_gate)
        {
            return list.ToArray();
        }
    }

    private async Task<CachedResult<GitHubGist>> RefreshDetailAsync(CancellationToken cancellationToken)
    {
        LastDetailRefreshToken = cancellationToken;
        DetailRefreshStarted.TrySetResult();
        try
        {
            await ReleaseDetailRefresh.Task.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            DetailRefreshCancelled.TrySetResult();
            throw;
        }

        DateTimeOffset now = DateTimeOffset.UtcNow;
        return new CachedResult<GitHubGist>(
            FreshDetail ?? CachedDetail ?? GistTestData.Gist("detail", "Detail"),
            CacheState.Fresh,
            now,
            now.AddMinutes(5));
    }

    private async Task<CachedResult<string>> RefreshRawAsync(CancellationToken cancellationToken)
    {
        LastRawRefreshToken = cancellationToken;
        RawRefreshStarted.TrySetResult();
        try
        {
            await ReleaseRawRefresh.Task.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            RawRefreshCancelled.TrySetResult();
            if (RawCancellationGate is { } gate)
            {
                await gate.Task;
            }

            throw;
        }

        DateTimeOffset now = DateTimeOffset.UtcNow;
        return new CachedResult<string>(FreshRawContent, CacheState.Fresh, now, now.AddMinutes(5));
    }

    private async Task<GistMutationResult<GitHubGist>> BlockMutationAsync(CancellationToken cancellationToken)
    {
        MutationStarted.TrySetResult();
        try
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return new GistMutationResult<GitHubGist>(GistTestData.Gist("created", "Created"), GistMutationDurability.Durable);
        }
        catch (OperationCanceledException)
        {
            MutationCancellationObserved = true;
            throw;
        }
    }

    private async Task<GistMutationResult<bool>> BlockDeleteAsync(CancellationToken cancellationToken)
    {
        await BlockMutationAsync(cancellationToken);
        return new GistMutationResult<bool>(true, GistMutationDurability.Durable);
    }
}
