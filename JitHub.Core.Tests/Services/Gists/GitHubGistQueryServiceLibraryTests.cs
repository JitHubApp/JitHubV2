using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub.Gists;
using JitHub.Core.Services.Authentication;
using JitHub.Core.Services.Gists;
using JitHub.Core.Services.GitHub;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Tests.TestSupport;
using Xunit;
using static JitHub.Core.Tests.TestSupport.GistQueryServiceHarness;

namespace JitHub.Core.Tests.Services.Gists;

/// <summary>
/// Covers restoring the saved Gist list, the index of saved pages, and how
/// saved changes are shown and confirmed against GitHub's pages.
/// </summary>
public sealed class GitHubGistQueryServiceLibraryTests
{
    [Fact]
    public async Task CachedLibrary_PublicAccessTokenReturnsAnEmptyMiss()
    {
        GistQueryServiceHarness harness = new();

        GistCachedLibrarySnapshot snapshot = await harness.Service.GetCachedLibraryAsync(
            GitHubAuthenticationConstants.PublicAccessToken,
            "42",
            100);

        Assert.Empty(snapshot.Items);
        Assert.Equal(0, snapshot.CachedPageCount);
        Assert.False(snapshot.IsComplete);
        Assert.Equal(CacheState.Miss, snapshot.CacheState);
        Assert.Empty(harness.Cache.Reads);
        Assert.Equal(0, harness.Journal.ReadCount);
    }

    [Fact]
    public async Task CachedLibrary_WithoutAnIndexStopsAtTheFirstMissingPage()
    {
        GistQueryServiceHarness harness = new();
        harness.Cache.Seed("42", PagePath(1, 2), GistList("a", "b"));
        harness.Cache.Seed("42", PagePath(3, 2), GistList("e"));

        GistCachedLibrarySnapshot snapshot = await harness.Service.GetCachedLibraryAsync("token", "42", 2);

        Assert.Equal(["a", "b"], snapshot.Items.Select(static gist => gist.Id));
        Assert.Equal(1, snapshot.CachedPageCount);
        Assert.False(snapshot.IsComplete);
        Assert.Equal(CacheState.Fresh, snapshot.CacheState);
        Assert.Equal([IndexPath(2), PagePath(1, 2), PagePath(2, 2)], harness.Cache.Reads);
    }

    [Fact]
    public async Task CachedLibrary_WithoutAnIndexEndsAtTheFirstShortPage()
    {
        GistQueryServiceHarness harness = new();
        harness.Cache.Seed("42", PagePath(1, 2), GistList("a", "b"));
        harness.Cache.Seed("42", PagePath(2, 2), GistList("c"));
        harness.Cache.Seed("42", PagePath(3, 2), GistList("d"));

        GistCachedLibrarySnapshot snapshot = await harness.Service.GetCachedLibraryAsync("token", "42", 2);

        Assert.Equal(["a", "b", "c"], snapshot.Items.Select(static gist => gist.Id));
        Assert.Equal(2, snapshot.CachedPageCount);
        Assert.True(snapshot.IsComplete);
        Assert.Equal([IndexPath(2), PagePath(1, 2), PagePath(2, 2)], harness.Cache.Reads);
    }

    [Fact]
    public async Task CachedLibrary_IsStaleWhenAnyPageIsStale()
    {
        GistQueryServiceHarness harness = new();
        harness.Cache.Seed("42", PagePath(1, 2), GistList("a", "b"));
        harness.Cache.Seed("42", PagePath(2, 2), GistList("c"), CacheState.Stale);

        GistCachedLibrarySnapshot snapshot = await harness.Service.GetCachedLibraryAsync("token", "42", 2);

        Assert.Equal(CacheState.Stale, snapshot.CacheState);
        Assert.True(snapshot.IsComplete);
    }

    [Fact]
    public async Task CachedLibrary_ShowsSavedNewGistsEvenWithoutSavedPages()
    {
        GistQueryServiceHarness harness = new();
        await harness.Journal.RecordUpsertAsync("42", "new", Gist("new"), isCreate: true);
        await harness.Journal.RecordUpsertAsync("42", "edited", Gist("edited"), isCreate: false);

        GistCachedLibrarySnapshot snapshot = await harness.Service.GetCachedLibraryAsync("token", "42", 100);

        Assert.Equal(["new"], snapshot.Items.Select(static gist => gist.Id));
        Assert.Equal(0, snapshot.CachedPageCount);
        Assert.False(snapshot.IsComplete);
        Assert.Equal(CacheState.Miss, snapshot.CacheState);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task CachedLibrary_IndexDecidesWhichPagesToReadAndWhetherTheyAreComplete(
        bool indexIsComplete,
        bool expectedComplete)
    {
        GistQueryServiceHarness harness = new();
        harness.Cache.Seed("42", IndexPath(2), new GistCachePageIndex
        {
            PageSize = 2,
            HighestKnownPage = 3,
            IsComplete = indexIsComplete
        });
        harness.Cache.Seed("42", PagePath(1, 2), GistList("a", "b"));
        harness.Cache.Seed("42", PagePath(2, 2), GistList("c", "d"));
        harness.Cache.Seed("42", PagePath(3, 2), GistList("e", "f"));
        harness.Cache.Seed("42", PagePath(4, 2), GistList("g"));

        GistCachedLibrarySnapshot snapshot = await harness.Service.GetCachedLibraryAsync("token", "42", 2);

        Assert.Equal(["a", "b", "c", "d", "e", "f"], snapshot.Items.Select(static gist => gist.Id));
        Assert.Equal(3, snapshot.CachedPageCount);
        Assert.Equal(expectedComplete, snapshot.IsComplete);
        Assert.Equal([IndexPath(2), PagePath(1, 2), PagePath(2, 2), PagePath(3, 2)], harness.Cache.Reads);
    }

    [Theory]
    [InlineData(3, 5)]
    [InlineData(2, 0)]
    public async Task CachedLibrary_IgnoresAnIndexThatDoesNotFit(int indexPageSize, int highestKnownPage)
    {
        GistQueryServiceHarness harness = new();
        harness.Cache.Seed("42", IndexPath(2), new GistCachePageIndex
        {
            PageSize = indexPageSize,
            HighestKnownPage = highestKnownPage,
            IsComplete = true
        });
        harness.Cache.Seed("42", PagePath(1, 2), GistList("a", "b"));
        harness.Cache.Seed("42", PagePath(3, 2), GistList("c"));

        GistCachedLibrarySnapshot snapshot = await harness.Service.GetCachedLibraryAsync("token", "42", 2);

        // Without a usable index, the read stops at the missing second page.
        Assert.Equal(["a", "b"], snapshot.Items.Select(static gist => gist.Id));
        Assert.False(snapshot.IsComplete);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-5, 1)]
    [InlineData(500, 100)]
    public async Task CachedLibrary_ClampsThePageSize(int requested, int expected)
    {
        GistQueryServiceHarness harness = new();

        await harness.Service.GetCachedLibraryAsync("token", "42", requested);

        Assert.Equal([IndexPath(expected), PagePath(1, expected)], harness.Cache.Reads);
    }

    [Fact]
    public async Task CachedLibrary_ReadsAtMostOneThousandPages()
    {
        GistQueryServiceHarness harness = new();
        harness.Cache.Seed("42", IndexPath(1), new GistCachePageIndex
        {
            PageSize = 1,
            HighestKnownPage = 1200,
            IsComplete = false
        });
        for (int page = 1; page <= 1001; page++)
        {
            harness.Cache.Seed("42", PagePath(page, 1), GistList($"g{page}"));
        }

        GistCachedLibrarySnapshot snapshot = await harness.Service.GetCachedLibraryAsync("token", "42", 1);

        Assert.Equal(1000, snapshot.Items.Length);
        Assert.Equal(1000, snapshot.CachedPageCount);
        Assert.False(snapshot.IsComplete);
        Assert.Equal(1001, harness.Cache.Reads.Count);
    }

    [Fact]
    public async Task CachedLibrary_KeepsTheLastCopyOfEachGistAndSkipsBlankIds()
    {
        GistQueryServiceHarness harness = new();
        harness.Cache.Seed("42", PagePath(1, 2), new[] { Gist("a", "first copy"), Gist(" ") });
        harness.Cache.Seed("42", PagePath(2, 2), new[] { Gist("a", "second copy") });

        GistCachedLibrarySnapshot snapshot = await harness.Service.GetCachedLibraryAsync("token", "42", 2);

        GitHubGist gist = Assert.Single(snapshot.Items);
        Assert.Equal("second copy", gist.Description);
        Assert.True(snapshot.IsComplete);
    }

    [Fact]
    public async Task CachedLibrary_AppliesSavedChangesInTheOrderTheyWereMade()
    {
        GistQueryServiceHarness harness = new();
        harness.Cache.Seed("42", PagePath(1, 5), GistList("a", "b", "c"));
        await harness.Journal.RecordUpsertAsync("42", "b", Gist("b", "edited"), isCreate: false);
        await harness.Journal.RecordDeleteAsync("42", "c");
        await harness.Journal.RecordUpsertAsync("42", "n", Gist("n"), isCreate: true);
        await harness.Journal.RecordUpsertAsync("42", "elsewhere", Gist("elsewhere"), isCreate: false);
        await harness.Journal.RecordUpsertAsync("42", "a", Gist("a", "created again"), isCreate: true);

        GistCachedLibrarySnapshot snapshot = await harness.Service.GetCachedLibraryAsync("token", "42", 5);

        Assert.Equal(["n", "a", "b"], snapshot.Items.Select(static gist => gist.Id));
        Assert.Equal("created again", snapshot.Items[1].Description);
        Assert.Equal("edited", snapshot.Items[2].Description);
    }

    [Fact]
    public async Task CachedLibrary_ShowsTheNewestSavedNewGistFirst()
    {
        GistQueryServiceHarness harness = new();
        harness.Cache.Seed("42", PagePath(1, 5), GistList("a"));
        await harness.Journal.RecordUpsertAsync("42", "older", Gist("older"), isCreate: true);
        await harness.Journal.RecordUpsertAsync("42", "newer", Gist("newer"), isCreate: true);

        GistCachedLibrarySnapshot snapshot = await harness.Service.GetCachedLibraryAsync("token", "42", 5);

        Assert.Equal(["newer", "older", "a"], snapshot.Items.Select(static gist => gist.Id));
    }

    [Fact]
    public async Task GetPage_RecordsTheHighestKnownPageAndWhetherTheListIsComplete()
    {
        Dictionary<string, GitHubGist[]> pages = [];
        GistQueryServiceHarness harness = new(query => new ScriptedGitHubResponse(pages[query.RelativePath]));

        async Task<GistCachePageIndex> LoadAsync(int page, int count)
        {
            pages[PagePath(page, 2)] = Enumerable.Range(1, count).Select(index => Gist($"{page}-{index}")).ToArray();
            await harness.Service.GetPageAsync("token", "42", page, 2);
            Assert.True(harness.Cache.TryGetValue("42", IndexPath(2), out object? value));
            return Assert.IsType<GistCachePageIndex>(value);
        }

        AssertIndex(await LoadAsync(2, 2), highestKnownPage: 2, isComplete: false);
        AssertIndex(await LoadAsync(1, 2), highestKnownPage: 2, isComplete: false);
        AssertIndex(await LoadAsync(3, 1), highestKnownPage: 3, isComplete: true);
        AssertIndex(await LoadAsync(1, 2), highestKnownPage: 3, isComplete: true);
        AssertIndex(await LoadAsync(3, 2), highestKnownPage: 3, isComplete: false);
        AssertIndex(await LoadAsync(2, 0), highestKnownPage: 2, isComplete: true);

        RecordedCacheWrite write = harness.Cache.Writes[^1];
        Assert.Equal(string.Empty, write.AccessToken);
        Assert.Equal("gist-cache-index", write.ResourceKind);
        Assert.Equal(TimeSpan.FromDays(30), write.Ttl);
        Assert.Equal([GistCacheTagPolicy.ListIndex("42")], write.Tags);
        Assert.Equal(GitHubRequestPriority.BackgroundRefresh, write.Priority);
    }

    [Fact]
    public async Task GetPage_SendsTheListQueryForTheTrimmedAccount()
    {
        GistQueryServiceHarness harness = new(static _ => new ScriptedGitHubResponse(GistList("a")));

        await harness.Service.GetPageAsync(
            "token",
            " 42 ",
            3,
            20,
            QueryFetchPolicy.RefreshInBackground,
            GitHubRequestPriority.UserInitiated);

        RecordedGitHubQuery query = Assert.Single(harness.Queries.Queries);
        Assert.Equal("token", query.AccessToken);
        Assert.Equal("42", query.UserId);
        Assert.Equal(HttpMethod.Get, query.Method);
        Assert.Equal(PagePath(3, 20), query.RelativePath);
        Assert.Equal(GitHubQueryKeys.Create("42", HttpMethod.Get, PagePath(3, 20)), query.CacheKey);
        Assert.Equal(GitHubCachePolicy.MutableResource, query.ResourceKind);
        Assert.Equal(GitHubCachePolicy.TtlForResource(GitHubCachePolicy.MutableResource), query.Ttl);
        Assert.Equal(typeof(GitHubGist[]), query.ResultType);
        Assert.Equal([GistCacheTagPolicy.List("42")], query.Tags);
        Assert.Equal(GitHubRequestPriority.UserInitiated, query.Priority);
        Assert.Null(query.AcceptMediaType);
        Assert.Equal(QueryFetchPolicy.RefreshInBackground, query.FetchPolicy);
        Assert.True(harness.Cache.TryGetValue("42", IndexPath(20), out _));
    }

    [Fact]
    public async Task GetPage_IndexWriteFailureDoesNotFailThePage()
    {
        GistQueryServiceHarness harness = new(static _ => new ScriptedGitHubResponse(GistList("a")));
        harness.Cache.FailWrite = static _ => new InvalidOperationException("The cache is full.");
        await harness.Journal.RecordDeleteAsync("42", "a");

        CachedResult<GitHubGist[]> result = await harness.Service.GetPageAsync("token", "42", 1, 100);

        Assert.Empty(result.Value!);
        Assert.Equal(1, harness.Journal.ReadCount);
    }

    [Fact]
    public async Task GetPage_IndexWriteCancelledByTheCallerIsThrown()
    {
        using CancellationTokenSource cancellation = new();
        GistQueryServiceHarness harness = new(static _ => new ScriptedGitHubResponse(GistList("a")));
        harness.Cache.FailWrite = _ =>
        {
            cancellation.Cancel();
            return new OperationCanceledException(cancellation.Token);
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => harness.Service.GetPageAsync(
            "token",
            "42",
            1,
            100,
            cancellationToken: cancellation.Token));

        Assert.Equal(0, harness.Journal.ReadCount);
    }

    [Fact]
    public async Task GetPage_IndexWriteCancelledByAnythingElseIsIgnored()
    {
        GistQueryServiceHarness harness = new(static _ => new ScriptedGitHubResponse(GistList("a")));
        harness.Cache.FailWrite = static _ => new OperationCanceledException();

        CachedResult<GitHubGist[]> result = await harness.Service.GetPageAsync("token", "42", 1, 100);

        Assert.Equal(["a"], result.Value!.Select(static gist => gist.Id));
    }

    [Fact]
    public async Task GetPage_WithoutAValueSkipsTheIndexAndSavedChanges()
    {
        InvalidOperationException refreshError = new("Offline.");
        GistQueryServiceHarness harness = new(_ => new ScriptedGitHubResponse(
            null,
            CacheState.Miss,
            IsRefreshInProgress: true,
            RefreshError: refreshError));

        CachedResult<GitHubGist[]> result = await harness.Service.GetPageAsync(
            "token",
            "42",
            1,
            100,
            QueryFetchPolicy.NetworkOnly);

        Assert.Null(result.Value);
        Assert.Equal(CacheState.Miss, result.CacheState);
        Assert.True(result.IsRefreshInProgress);
        Assert.Same(refreshError, result.RefreshError);
        Assert.Empty(harness.Cache.Writes);
        Assert.Equal(0, harness.Journal.ReadCount);
    }

    [Fact]
    public async Task GetPage_ShowsSavedNewGistsOnlyOnTheFirstPage()
    {
        GistQueryServiceHarness harness = new(static query => new ScriptedGitHubResponse(
            query.RelativePath == PagePath(1, 2) ? GistList("a", "b") : GistList("c", "d")));
        await harness.Journal.RecordUpsertAsync("42", "n", Gist("n"), isCreate: true);
        await harness.Journal.RecordUpsertAsync("42", "c", Gist("c", "edited"), isCreate: false);
        await harness.Journal.RecordDeleteAsync("42", "d");

        CachedResult<GitHubGist[]> first = await harness.Service.GetPageAsync("token", "42", 1, 2);
        CachedResult<GitHubGist[]> second = await harness.Service.GetPageAsync("token", "42", 2, 2);

        Assert.Equal(["n", "a", "b"], first.Value!.Select(static gist => gist.Id));
        Assert.Equal(["c"], second.Value!.Select(static gist => gist.Id));
        Assert.Equal("edited", second.Value![0].Description);
        Assert.Equal(CacheState.Fresh, second.CacheState);
    }

    [Fact]
    public async Task NetworkOnlyPages_ConfirmSavedChangesAfterTheLastPage()
    {
        GistQueryServiceHarness harness = new(static query => new ScriptedGitHubResponse(
            query.RelativePath == PagePath(1, 2) ? new[] { Gist("a"), Gist("n", "new") } : GistList("b")));
        await harness.Journal.RecordUpsertAsync("42", "n", Gist("n", "new"), isCreate: true);
        await harness.Journal.RecordDeleteAsync("42", "d");

        await harness.Service.GetPageAsync("token", "42", 1, 2, QueryFetchPolicy.NetworkOnly);
        Assert.Empty(harness.Journal.Removals);

        await harness.Service.GetPageAsync("token", "42", 2, 2, QueryFetchPolicy.NetworkOnly);

        Assert.Equal([("42", "n"), ("42", "d")], harness.Journal.Removals);
        (string? userId, IReadOnlyList<string> tags) = Assert.Single(harness.Queries.Invalidations);
        Assert.Equal("42", userId);
        Assert.Equal([GistCacheTagPolicy.Detail("42", "d")], tags);
    }

    [Fact]
    public async Task NetworkOnlyPages_DoNotConfirmWhenPagesArriveOutOfOrder()
    {
        GistQueryServiceHarness harness = new(static query => new ScriptedGitHubResponse(
            query.RelativePath == PagePath(1, 2) ? GistList("a", "b") : GistList("c")));
        await harness.Journal.RecordDeleteAsync("42", "d");

        await harness.Service.GetPageAsync("token", "42", 2, 2, QueryFetchPolicy.NetworkOnly);
        await harness.Service.GetPageAsync("token", "42", 1, 2, QueryFetchPolicy.NetworkOnly);
        await harness.Service.GetPageAsync("token", "42", 3, 2, QueryFetchPolicy.NetworkOnly);
        await harness.Service.GetPageAsync("token", "42", 2, 2, QueryFetchPolicy.NetworkOnly);
        Assert.Empty(harness.Journal.Removals);

        await harness.Service.GetPageAsync("token", "42", 1, 2, QueryFetchPolicy.NetworkOnly);
        await harness.Service.GetPageAsync("token", "42", 2, 2, QueryFetchPolicy.NetworkOnly);

        Assert.Equal([("42", "d")], harness.Journal.Removals);
    }

    [Fact]
    public async Task NetworkOnlyPages_RestartWhenThePageSizeChanges()
    {
        GistQueryServiceHarness harness = new(static query => new ScriptedGitHubResponse(
            query.RelativePath == PagePath(1, 2) ? GistList("a", "b") : GistList("c")));
        await harness.Journal.RecordDeleteAsync("42", "d");

        await harness.Service.GetPageAsync("token", "42", 1, 2, QueryFetchPolicy.NetworkOnly);
        await harness.Service.GetPageAsync("token", "42", 2, 3, QueryFetchPolicy.NetworkOnly);
        Assert.Empty(harness.Journal.Removals);

        await harness.Service.GetPageAsync("token", "42", 1, 3, QueryFetchPolicy.NetworkOnly);

        Assert.Equal([("42", "d")], harness.Journal.Removals);
    }

    [Fact]
    public async Task NetworkOnlyPages_StartOverFromTheFirstPage()
    {
        bool secondRound = false;
        GistQueryServiceHarness harness = new(query => new ScriptedGitHubResponse(
            query.RelativePath == PagePath(1, 2)
                ? secondRound ? GistList("a", "b") : new[] { Gist("a"), Gist("n", "new") }
                : Array.Empty<GitHubGist>()));
        await harness.Journal.RecordUpsertAsync("42", "n", Gist("n", "new"), isCreate: true);

        await harness.Service.GetPageAsync("token", "42", 1, 2, QueryFetchPolicy.NetworkOnly);
        secondRound = true;
        await harness.Service.GetPageAsync("token", "42", 1, 2, QueryFetchPolicy.NetworkOnly);
        await harness.Service.GetPageAsync("token", "42", 2, 2, QueryFetchPolicy.NetworkOnly);

        // The second round no longer has the new Gist, so it stays saved.
        Assert.Empty(harness.Journal.Removals);
    }

    [Theory]
    [InlineData("new", true, "new.txt", true)]
    [InlineData("new", true, "NEW.TXT", true)]
    [InlineData("changed", true, "new.txt", false)]
    [InlineData("new", false, "new.txt", false)]
    [InlineData("new", true, "other.txt", false)]
    public async Task NetworkOnlyPages_ConfirmANewGistOnlyWhenItsListDetailsMatch(
        string serverDescription,
        bool serverIsPublic,
        string serverFile,
        bool expectedConfirmed)
    {
        GistQueryServiceHarness harness = new(_ => new ScriptedGitHubResponse(
            new[] { Gist("n", serverDescription, serverIsPublic, serverFile) }));
        await harness.Journal.RecordUpsertAsync("42", "n", Gist("n", "new", true, "new.txt"), isCreate: true);

        await harness.Service.GetPageAsync("token", "42", 1, 100, QueryFetchPolicy.NetworkOnly);

        Assert.Equal(expectedConfirmed, harness.Journal.Removals.Count == 1);
        Assert.Empty(harness.Queries.Invalidations);
    }

    [Fact]
    public async Task NetworkOnlyPages_TreatAMissingDescriptionAsEmpty()
    {
        GitHubGist server = Gist("n");
        server.Description = string.Empty;
        GitHubGist saved = Gist("n");
        saved.Description = null;
        GistQueryServiceHarness harness = new(_ => new ScriptedGitHubResponse(new[] { server }));
        await harness.Journal.RecordUpsertAsync("42", "n", saved, isCreate: true);

        await harness.Service.GetPageAsync("token", "42", 1, 100, QueryFetchPolicy.NetworkOnly);

        Assert.Equal([("42", "n")], harness.Journal.Removals);
    }

    [Fact]
    public async Task NetworkOnlyPages_NeverConfirmEditsOrMissingNewGists()
    {
        GistQueryServiceHarness harness = new(static _ => new ScriptedGitHubResponse(GistList("u", "d")));
        await harness.Journal.RecordUpsertAsync("42", "u", Gist("u"), isCreate: false);
        await harness.Journal.RecordUpsertAsync("42", "n", Gist("n"), isCreate: true);
        await harness.Journal.RecordDeleteAsync("42", "d");

        await harness.Service.GetPageAsync("token", "42", 1, 100, QueryFetchPolicy.NetworkOnly);

        Assert.Empty(harness.Journal.Removals);
        Assert.Equal(3, harness.Journal.Entries("42").Count);
    }

    [Theory]
    [InlineData(QueryFetchPolicy.StaleFirst)]
    [InlineData(QueryFetchPolicy.CacheFirst)]
    [InlineData(QueryFetchPolicy.RefreshInBackground)]
    public async Task PagesNotReadFromTheNetwork_DoNotConfirmSavedChanges(QueryFetchPolicy fetchPolicy)
    {
        GistQueryServiceHarness harness = new(static _ => new ScriptedGitHubResponse(GistList("a")));
        await harness.Journal.RecordDeleteAsync("42", "d");

        await harness.Service.GetPageAsync("token", "42", 1, 100, fetchPolicy);

        Assert.Empty(harness.Journal.Removals);
        Assert.Empty(harness.Queries.Invalidations);
    }

    [Fact]
    public async Task NetworkOnlyPages_TrackEachAccountSeparately()
    {
        GistQueryServiceHarness harness = new(static query => new ScriptedGitHubResponse(
            query.UserId == "42" && query.RelativePath == PagePath(1, 2) ? GistList("a", "b") : GistList("c")));
        await harness.Journal.RecordDeleteAsync("42", "d");
        await harness.Journal.RecordDeleteAsync("84", "d");

        await harness.Service.GetPageAsync("token-a", "42", 1, 2, QueryFetchPolicy.NetworkOnly);
        await harness.Service.GetPageAsync("token-b", "84", 1, 2, QueryFetchPolicy.NetworkOnly);
        Assert.Equal([("84", "d")], harness.Journal.Removals);

        await harness.Service.GetPageAsync("token-a", "42", 2, 2, QueryFetchPolicy.NetworkOnly);

        Assert.Equal([("84", "d"), ("42", "d")], harness.Journal.Removals);
    }

    private static void AssertIndex(GistCachePageIndex index, int highestKnownPage, bool isComplete)
    {
        Assert.Equal(2, index.PageSize);
        Assert.Equal(highestKnownPage, index.HighestKnownPage);
        Assert.Equal(isComplete, index.IsComplete);
    }
}
