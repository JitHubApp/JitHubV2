using System.Net.Http;
using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.Services.Authentication;
using JitHub.Core.Services.GitHub;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.Repositories;
using JitHub.Core.Services.Stars;
using JitHub.Core.Services.Telemetry;
using JitHub.Core.Tests.TestSupport;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace JitHub.Core.Tests.Services.Stars;

/// <summary>
/// Checks what callers see when star library work succeeds, fails or is stopped:
/// saved state, change events and telemetry.
/// </summary>
public sealed class GitHubStarLibraryServiceOutcomeTests : IDisposable
{
    private const string User = "u1";

    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "JitHubStarServiceOutcomeTests",
        Guid.NewGuid().ToString("N"));
    private readonly RecordingTelemetryService _telemetry = new();
    private readonly IGitHubClientService _client = Substitute.For<IGitHubClientService>();
    private readonly IGitHubStarQueryService _starQuery = Substitute.For<IGitHubStarQueryService>();
    private readonly IGitHubRepositoryQueryService _repositoryQuery = Substitute.For<IGitHubRepositoryQueryService>();
    private readonly IGitHubQueryService _cache = Substitute.For<IGitHubQueryService>();

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // SQLite can still hold a pooled file. The folder is unique and in the temp directory.
        }
    }

    [Theory]
    [InlineData(true, "full")]
    [InlineData(false, "incremental")]
    public async Task Synchronize_Success_SavesStateAndReportsItOnce(bool forceFull, string source)
    {
        SqliteStarLibraryStore store = await CreateStoreAsync();
        DateTimeOffset previousSync = DateTimeOffset.UtcNow.AddMinutes(-5);
        await store.SaveSyncStateAsync(new StarSyncState(User, previousSync, previousSync, true, false, 0, string.Empty));
        ReturnsStars(Star(42));
        GitHubStarLibraryService service = CreateService(store);
        List<StarLibraryChangeKind> changes = RecordChanges(service);

        StarSyncState result = await service.SynchronizeAsync("token", User, forceFull);

        Assert.True(result.IsComplete);
        Assert.False(result.IsSyncing);
        Assert.Equal(1, result.IndexedCount);
        Assert.Equal(string.Empty, result.ErrorMessage);
        Assert.Equal(forceFull, result.LastFullSync > previousSync);
        Assert.True(result.LastIncrementalSync > previousSync);
        Assert.Equal(result.IndexedCount, (await store.GetSyncStateAsync(User)).IndexedCount);
        AssertSyncTelemetry(TelemetryTaxonomy.Results.Success, source, "1");
        Assert.Equal(
            [StarLibraryChangeKind.Sync, StarLibraryChangeKind.Items, StarLibraryChangeKind.Sync],
            changes.Where(kind => kind != StarLibraryChangeKind.Degraded));
    }

    [Fact]
    public async Task Synchronize_Failure_KeepsPreviousStateAndReportsItOnce()
    {
        SqliteStarLibraryStore store = await CreateStoreAsync();
        await store.UpsertPageAsync(User, [Star(42)], "initial");
        DateTimeOffset previousSync = DateTimeOffset.UtcNow.AddMinutes(-5);
        await store.SaveSyncStateAsync(new StarSyncState(User, previousSync, previousSync, true, false, 1, string.Empty));
        _starQuery.GetPageAsync(default!, default!, default, default, default, default)
            .ReturnsForAnyArgs<CachedResult<GitHubStarredRepository[]>>(_ => throw new HttpRequestException("offline"));
        GitHubStarLibraryService service = CreateService(store);
        List<StarLibraryChangeKind> changes = RecordChanges(service);

        StarSyncState result = await service.SynchronizeAsync("token", User, forceFull: true);

        // No page was saved, so the existing index is still complete.
        Assert.True(result.IsComplete);
        Assert.False(result.IsSyncing);
        Assert.Equal(1, result.IndexedCount);
        Assert.NotEmpty(result.ErrorMessage);
        Assert.False((await store.GetSyncStateAsync(User)).IsSyncing);
        AssertSyncTelemetry(TelemetryTaxonomy.Results.Error, TelemetryTaxonomy.Sources.Full, "1");
        Assert.Equal(
            [StarLibraryChangeKind.Sync, StarLibraryChangeKind.Sync],
            changes.Where(kind => kind != StarLibraryChangeKind.Degraded));
    }

    [Fact]
    public async Task Synchronize_SavesPagesBeforeSendingPendingChanges()
    {
        SqliteStarLibraryStore store = await CreateStoreAsync();
        await store.SavePendingMutationAsync(Pending(7, desiredStarred: false));
        List<string> calls = [];
        _starQuery.GetPageAsync(default!, default!, default, default, default, default)
            .ReturnsForAnyArgs(_ =>
            {
                calls.Add("page");
                return Page(Star(42));
            });
        _client.UnstarRepositoryAsync(default!, default!, default!, default)
            .ReturnsForAnyArgs(_ =>
            {
                calls.Add("send");
                return Task.CompletedTask;
            });

        await CreateService(store).SynchronizeAsync("token", User, forceFull: true);

        Assert.Equal(["page", "send"], calls);
    }

    [Fact]
    public async Task Flush_StopsAtFirstFailureAndKeepsEveryUnsentChange()
    {
        SqliteStarLibraryStore store = await CreateStoreAsync();
        await store.SavePendingMutationAsync(Pending(1, desiredStarred: true, minutesAgo: 3));
        await store.SavePendingMutationAsync(Pending(2, desiredStarred: false, minutesAgo: 2));
        await store.SavePendingMutationAsync(Pending(3, desiredStarred: true, minutesAgo: 1));
        _client.UnstarRepositoryAsync("token", "owner", "repo-2", Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("offline"));

        await CreateService(store).FlushPendingMutationsAsync("token", User);

        await _client.Received(1).StarRepositoryAsync("token", "owner", "repo-1", Arg.Any<CancellationToken>());
        await _client.DidNotReceive().StarRepositoryAsync("token", "owner", "repo-3", Arg.Any<CancellationToken>());
        IReadOnlyList<StarPendingMutation> remaining = await store.GetPendingMutationsAsync(User);
        Assert.Equal([(2L, 1), (3L, 0)], remaining.Select(item => (item.RepositoryId, item.AttemptCount)));
        Assert.NotEmpty(remaining[0].LastError);
        Assert.Equal(
            [("sync_star", "success"), ("sync_unstar", "deferred")],
            ActionTelemetry().Select(item => (item["action"], item["result"])));
    }

    [Fact]
    public async Task Flush_Cancellation_KeepsTheChangeWithoutCountingAnAttempt()
    {
        SqliteStarLibraryStore store = await CreateStoreAsync();
        await store.SavePendingMutationAsync(Pending(1, desiredStarred: true));
        _client.StarRepositoryAsync(default!, default!, default!, default)
            .ThrowsAsyncForAnyArgs(new OperationCanceledException());
        GitHubStarLibraryService service = CreateService(store);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => service.FlushPendingMutationsAsync("token", User));

        Assert.Equal(0, Assert.Single(await store.GetPendingMutationsAsync(User)).AttemptCount);
        Assert.Empty(ActionTelemetry());

        // The canceled flush must release its lock, or this call would never finish.
        _client.StarRepositoryAsync(default!, default!, default!, default).ReturnsForAnyArgs(Task.CompletedTask);
        await service.FlushPendingMutationsAsync("token", User).WaitAsync(AsyncTestWait.HangGuard);
        Assert.Empty(await store.GetPendingMutationsAsync(User));
    }

    [Fact]
    public async Task Flush_PublicToken_ClearsTheChangeWithoutContactingGitHub()
    {
        SqliteStarLibraryStore store = await CreateStoreAsync();
        await store.SavePendingMutationAsync(Pending(1, desiredStarred: true));

        await CreateService(store).FlushPendingMutationsAsync(
            GitHubAuthenticationConstants.PublicAccessToken,
            User);

        Assert.Empty(_client.ReceivedCalls());
        Assert.Empty(await store.GetPendingMutationsAsync(User));
    }

    [Fact]
    public async Task UnstarAndRestore_ReportQueuedChangesAndRefreshOtherViews()
    {
        SqliteStarLibraryStore store = await CreateStoreAsync();
        await store.UpsertPageAsync(User, [Star(42)], "initial");
        StarLibraryItem item = Assert.Single((await store.QueryAsync(Query())).Items);
        GitHubStarLibraryService service = CreateService(store);
        List<StarLibraryChangeKind> changes = RecordChanges(service);

        await service.UnstarAsync("token", User, item);
        await service.RestoreStarAsync("token", User, item, []);

        Assert.Equal(
            [("unstar", "queued"), ("undo_unstar", "queued")],
            ActionTelemetry()
                .Where(entry => entry["result"] == TelemetryTaxonomy.Results.Queued)
                .Select(entry => (entry["action"], entry["result"])));
        Assert.Equal(
            [
                StarLibraryChangeKind.Items, StarLibraryChangeKind.Categories,
                StarLibraryChangeKind.Items, StarLibraryChangeKind.Categories
            ],
            changes);
        await _cache.Received(2).InvalidateTagsAsync(
            User,
            Arg.Is<IReadOnlyCollection<string>>(tags => tags.SequenceEqual(
                new[] { "me-stars", "star-library", "profile-stars", "dashboard-starred-repos" })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StarNotification_WhenRepositoryCannotLoad_QueuesRecovery()
    {
        SqliteStarLibraryStore store = await CreateStoreAsync();
        _repositoryQuery.GetRepositoryAsync(default!, default!, default!, default!, default, default, default)
            .ReturnsForAnyArgs<CachedResult<GitHubRepository>>(_ => throw new HttpRequestException("offline"));
        GitHubStarLibraryService service = CreateService(store);
        List<StarLibraryChangeKind> changes = RecordChanges(service);

        await Assert.ThrowsAsync<StarLibraryDegradedException>(
            () => service.NotifyRepositoryStarStateChangedAsync("token", User, "owner/repo", isStarred: true));

        Assert.Equal(1, service.GetDegradedState(User).PendingRecoveryCount);
        IReadOnlyDictionary<string, string?> hydrate = Assert.Single(
            ActionTelemetry(),
            entry => entry["action"] == TelemetryTaxonomy.Actions.Hydrate);
        Assert.Equal(TelemetryTaxonomy.Results.Error, hydrate["result"]);
        Assert.Equal(
            [
                StarLibraryChangeKind.Degraded,
                StarLibraryChangeKind.Items,
                StarLibraryChangeKind.Categories,
                StarLibraryChangeKind.ProjectionInvalidated
            ],
            changes.Take(4));
    }

    [Fact]
    public async Task UnstarNotification_RemovesTheRepositoryWithoutLoadingIt()
    {
        SqliteStarLibraryStore store = await CreateStoreAsync();
        await store.UpsertPageAsync(User, [Star(42)], "initial");
        GitHubStarLibraryService service = CreateService(store);

        await service.NotifyRepositoryStarStateChangedAsync("token", User, "owner/repo-42", isStarred: false);

        Assert.Empty((await store.QueryAsync(Query())).Items);
        Assert.Empty(_repositoryQuery.ReceivedCalls());
        Assert.False(service.GetDegradedState(User).IsDegraded);
    }

    [Fact]
    public async Task ClearAccountState_ResetsOnlyThatAccountsDegradedState()
    {
        SqliteStarLibraryStore store = await CreateStoreAsync();
        GitHubStarLibraryService service = CreateService(store);
        foreach (string user in new[] { User, "u2" })
        {
            await Assert.ThrowsAsync<StarLibraryDegradedException>(
                () => service.NotifyRepositoryStarStateChangedAsync("token", user, "invalid", isStarred: true));
        }

        await service.ClearAccountStateAsync(User);

        Assert.False(service.GetDegradedState(User).IsDegraded);
        Assert.True(service.GetDegradedState("u2").IsDegraded);
    }

    [Fact]
    public async Task Changed_IsRaisedByTheServiceForTheChangedAccount()
    {
        SqliteStarLibraryStore store = await CreateStoreAsync();
        GitHubStarLibraryService service = CreateService(store);
        List<(object? Sender, StarLibraryChangedEventArgs Args)> raised = [];
        service.Changed += (sender, args) => raised.Add((sender, args));

        await service.CreateCategoryAsync(User, "Category", "#74BEA7");

        (object? sender, StarLibraryChangedEventArgs args) = Assert.Single(raised);
        Assert.Same(service, sender);
        Assert.Equal(new StarLibraryChangedEventArgs(User, StarLibraryChangeKind.Categories), args);
    }

    [Fact]
    public async Task Dispose_RejectsEveryKindOfWork_AndCanBeRepeated()
    {
        SqliteStarLibraryStore store = await CreateStoreAsync();
        await store.UpsertPageAsync(User, [Star(42)], "initial");
        StarLibraryItem item = Assert.Single((await store.QueryAsync(Query())).Items);
        GitHubStarLibraryService service = CreateService(store);
        service.Dispose();
        service.Dispose();

        Func<Task>[] operations =
        [
            () => service.LoadCachedPageAsync("token", User, Query()),
            () => service.InitializeAsync("token", User, Query()),
            () => service.QueryAsync(Query()),
            () => service.SynchronizeAsync("token", User),
            () => service.CreateCategoryAsync(User, "Category", "#74BEA7"),
            () => service.UnstarAsync("token", User, item),
            () => service.RestoreStarAsync("token", User, item, []),
            () => service.FlushPendingMutationsAsync("token", User),
            () => service.NotifyRepositoryStarStateChangedAsync("token", User, "owner/repo", isStarred: true),
            () => service.NotifyRepositoryStarStateChangedAsync("token", User, item.Repository, isStarred: false)
        ];
        foreach (Func<Task> operation in operations)
        {
            ObjectDisposedException exception = await Assert.ThrowsAsync<ObjectDisposedException>(operation);
            Assert.Equal(nameof(GitHubStarLibraryService), exception.ObjectName);
        }

        Assert.Empty(_starQuery.ReceivedCalls());
        Assert.Empty(_client.ReceivedCalls());
        Assert.Equal(0, service.SyncCoordinatorCount);
    }

    private GitHubStarLibraryService CreateService(SqliteStarLibraryStore store) =>
        new(store, _starQuery, _repositoryQuery, _client, _cache, _telemetry);

    private async Task<SqliteStarLibraryStore> CreateStoreAsync()
    {
        Directory.CreateDirectory(_root);
        SqliteStarLibraryStore store = new(Path.Combine(_root, "stars.db"));
        await store.InitializeAsync();
        return store;
    }

    private void ReturnsStars(params GitHubStarredRepository[] repositories) =>
        _starQuery.GetPageAsync(default!, default!, default, default, default, default)
            .ReturnsForAnyArgs(_ => Page(repositories));

    private static CachedResult<GitHubStarredRepository[]> Page(params GitHubStarredRepository[] repositories) =>
        new(repositories, CacheState.Fresh, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMinutes(30));

    private static List<StarLibraryChangeKind> RecordChanges(GitHubStarLibraryService service)
    {
        List<StarLibraryChangeKind> changes = [];
        service.Changed += (_, args) => changes.Add(args.Kind);
        return changes;
    }

    private IEnumerable<IReadOnlyDictionary<string, string?>> ActionTelemetry() =>
        _telemetry.Events
            .Where(entry => entry.Name == "stars.action.executed")
            .Select(entry => entry.Properties);

    private void AssertSyncTelemetry(string result, string source, string countBucket)
    {
        RecordedTelemetryEvent completed = Assert.Single(
            _telemetry.Events,
            entry => entry.Name == "stars.sync.completed");
        Assert.Equal(
            ["count_bucket", "duration_bucket", "result", "source"],
            completed.Properties.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(result, completed.Properties["result"]);
        Assert.Equal(source, completed.Properties["source"]);
        Assert.Equal(countBucket, completed.Properties["count_bucket"]);
        Assert.False(string.IsNullOrEmpty(completed.Properties["duration_bucket"]));
    }

    private static StarPendingMutation Pending(long id, bool desiredStarred, int minutesAgo = 1) =>
        new(
            User,
            id,
            "owner",
            $"repo-{id}",
            desiredStarred,
            DateTimeOffset.UtcNow.AddMinutes(-minutesAgo),
            0,
            string.Empty);

    private static StarLibraryQuery Query() =>
        new(User, StarSmartList.All, null, string.Empty, StarLibraryFilter.Empty, StarLibrarySort.RecentlyStarred, 0, 100);

    private static GitHubStarredRepository Star(long id) => new()
    {
        StarredAt = DateTimeOffset.UtcNow,
        Repository = new GitHubRepository
        {
            Id = id,
            Name = $"repo-{id}",
            FullName = $"owner/repo-{id}",
            HtmlUrl = $"https://github.com/owner/repo-{id}",
            Owner = new GitHubRepositoryOwner { Login = "owner" }
        }
    };
}
