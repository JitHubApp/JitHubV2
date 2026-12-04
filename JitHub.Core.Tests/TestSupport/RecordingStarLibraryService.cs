using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.Services.Stars;

namespace JitHub.Core.Tests.TestSupport;

/// <summary>
/// A star library that records each call in one line and answers from scripts.
/// </summary>
internal sealed class RecordingStarLibraryService : IGitHubStarLibraryService
{
    private readonly object _gate = new();
    private readonly List<string> _calls = [];

    public event EventHandler<StarLibraryChangedEventArgs>? Changed;

    /// <summary>Gets every call so far, oldest first.</summary>
    public IReadOnlyList<string> Calls
    {
        get
        {
            lock (_gate)
            {
                return _calls.ToArray();
            }
        }
    }

    public int ChangedSubscriberCount => Changed?.GetInvocationList().Length ?? 0;

    public StarLibraryDegradedState DegradedState { get; set; } = StarLibraryDegradedState.Healthy;

    public Func<StarLibraryQuery, CancellationToken, Task<StarLibraryPage>> CachedPage { get; set; } =
        static (_, _) => Task.FromResult(StarLibraryData.Page());

    public Func<StarLibraryQuery, CancellationToken, Task<StarLibrarySnapshot>> Snapshot { get; set; } =
        static (_, _) => Task.FromResult(StarLibraryData.Snapshot());

    public Func<StarLibraryQuery, CancellationToken, Task<StarLibraryPage>> Query { get; set; } =
        static (_, _) => Task.FromResult(StarLibraryData.Page());

    public Func<CancellationToken, Task<StarSyncState>> Synchronize { get; set; } =
        static _ => Task.FromResult(StarLibraryData.Sync());

    public Func<string, string, StarCategory> CreatedCategory { get; set; } =
        static (name, color) => StarLibraryData.Category("new", name, color: color);

    /// <summary>Runs before every call that changes the library, so a test can fail or block it.</summary>
    public Func<CancellationToken, Task> Mutation { get; set; } = static _ => Task.CompletedTask;

    public void ClearCalls()
    {
        lock (_gate)
        {
            _calls.Clear();
        }
    }

    public void RaiseChanged(string userId, StarLibraryChangeKind kind) =>
        Changed?.Invoke(this, new StarLibraryChangedEventArgs(userId, kind));

    public StarLibraryDegradedState GetDegradedState(string userId)
    {
        Record($"GetDegradedState user={userId}");
        return DegradedState;
    }

    public Task ClearAccountStateAsync(string userId, CancellationToken cancellationToken = default)
    {
        Record($"ClearAccountState user={userId}");
        return Task.CompletedTask;
    }

    public Task<StarLibraryPage> LoadCachedPageAsync(
        string accessToken,
        string userId,
        StarLibraryQuery query,
        CancellationToken cancellationToken = default)
    {
        Record($"LoadCachedPage token={accessToken} user={userId} query={StarLibraryData.Describe(query)}");
        return CachedPage(query, cancellationToken);
    }

    public Task<StarLibrarySnapshot> InitializeAsync(
        string accessToken,
        string userId,
        StarLibraryQuery query,
        CancellationToken cancellationToken = default)
    {
        Record($"Initialize token={accessToken} user={userId} query={StarLibraryData.Describe(query)}");
        return Snapshot(query, cancellationToken);
    }

    public Task<StarLibraryPage> QueryAsync(StarLibraryQuery query, CancellationToken cancellationToken = default)
    {
        Record($"Query {StarLibraryData.Describe(query)}");
        return Query(query, cancellationToken);
    }

    public Task<StarSyncState> SynchronizeAsync(
        string accessToken,
        string userId,
        bool forceFull = false,
        CancellationToken cancellationToken = default)
    {
        Record($"Synchronize token={accessToken} user={userId} full={forceFull}");
        return Synchronize(cancellationToken);
    }

    public async Task<StarCategory> CreateCategoryAsync(
        string userId,
        string name,
        string color,
        CancellationToken cancellationToken = default)
    {
        Record($"CreateCategory user={userId} name={name} color={color}");
        await Mutation(cancellationToken);
        return CreatedCategory(name, color);
    }

    public async Task<StarCategory> UpdateCategoryAsync(
        string userId,
        string categoryId,
        string name,
        string color,
        CancellationToken cancellationToken = default)
    {
        Record($"UpdateCategory user={userId} id={categoryId} name={name} color={color}");
        await Mutation(cancellationToken);
        return StarLibraryData.Category(categoryId, name, color: color);
    }

    public Task DeleteCategoryAsync(string userId, string categoryId, CancellationToken cancellationToken = default)
    {
        Record($"DeleteCategory user={userId} id={categoryId}");
        return Mutation(cancellationToken);
    }

    public Task ReorderCategoryAsync(
        string userId,
        string categoryId,
        int targetPosition,
        CancellationToken cancellationToken = default)
    {
        Record($"ReorderCategory user={userId} id={categoryId} target={targetPosition}");
        return Mutation(cancellationToken);
    }

    public Task AddToCategoryAsync(
        string userId,
        string categoryId,
        IReadOnlyCollection<long> repositoryIds,
        CancellationToken cancellationToken = default)
    {
        Record($"AddToCategory user={userId} id={categoryId} repositories={string.Join(',', repositoryIds)}");
        return Mutation(cancellationToken);
    }

    public Task RemoveFromCategoryAsync(
        string userId,
        string categoryId,
        IReadOnlyCollection<long> repositoryIds,
        CancellationToken cancellationToken = default)
    {
        Record($"RemoveFromCategory user={userId} id={categoryId} repositories={string.Join(',', repositoryIds)}");
        return Mutation(cancellationToken);
    }

    public Task UnstarAsync(
        string accessToken,
        string userId,
        StarLibraryItem item,
        CancellationToken cancellationToken = default)
    {
        Record($"Unstar token={accessToken} user={userId} repository={item.Repository.Id}");
        return Mutation(cancellationToken);
    }

    public Task RestoreStarAsync(
        string accessToken,
        string userId,
        StarLibraryItem item,
        IReadOnlyList<string> categoryIds,
        CancellationToken cancellationToken = default)
    {
        Record($"RestoreStar token={accessToken} user={userId} repository={item.Repository.Id} categories={string.Join(',', categoryIds)}");
        return Mutation(cancellationToken);
    }

    public Task FlushPendingMutationsAsync(string accessToken, string userId, CancellationToken cancellationToken = default)
    {
        Record($"FlushPendingMutations token={accessToken} user={userId}");
        return Task.CompletedTask;
    }

    public Task NotifyRepositoryStarStateChangedAsync(
        string accessToken,
        string userId,
        string fullName,
        bool isStarred,
        CancellationToken cancellationToken = default)
    {
        Record($"NotifyStarState token={accessToken} user={userId} repository={fullName} starred={isStarred}");
        return Task.CompletedTask;
    }

    public Task NotifyRepositoryStarStateChangedAsync(
        string accessToken,
        string userId,
        GitHubRepository repository,
        bool isStarred,
        CancellationToken cancellationToken = default)
    {
        Record($"NotifyStarState token={accessToken} user={userId} repository={repository.FullName} starred={isStarred}");
        return Task.CompletedTask;
    }

    private void Record(string call)
    {
        lock (_gate)
        {
            _calls.Add(call);
        }
    }
}
