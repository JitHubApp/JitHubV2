using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub.Gists;
using JitHub.Core.Services.Gists;
using JitHub.Core.Services.GitHub;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Tests.TestSupport;
using Xunit;
using static JitHub.Core.Tests.TestSupport.GistQueryServiceHarness;

namespace JitHub.Core.Tests.Services.Gists;

/// <summary>Covers reading one Gist, including changes saved while GitHub catches up.</summary>
public sealed class GitHubGistQueryServiceDetailTests
{
    [Fact]
    public async Task GetDetail_SendsTheDetailQueryForTheTrimmedGist()
    {
        GistQueryServiceHarness harness = new(static _ => new ScriptedGitHubResponse(Gist("a b")));

        CachedResult<GitHubGist> result = await harness.Service.GetDetailAsync(
            "token",
            " 42 ",
            " a b ",
            QueryFetchPolicy.CacheFirst,
            GitHubRequestPriority.BackgroundRefresh);

        RecordedGitHubQuery query = Assert.Single(harness.Queries.Queries);
        Assert.Equal("token", query.AccessToken);
        Assert.Equal("42", query.UserId);
        Assert.Equal("gists/a%20b", query.RelativePath);
        Assert.Equal(GitHubQueryKeys.Create("42", HttpMethod.Get, "gists/a%20b"), query.CacheKey);
        Assert.Equal(GitHubCachePolicy.MutableResource, query.ResourceKind);
        Assert.Equal(typeof(GitHubGist), query.ResultType);
        Assert.Equal([GistCacheTagPolicy.Detail("42", "a b")], query.Tags);
        Assert.Equal(GitHubRequestPriority.BackgroundRefresh, query.Priority);
        Assert.Equal(QueryFetchPolicy.CacheFirst, query.FetchPolicy);
        Assert.Equal("a b", result.Value!.Id);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task GetDetail_RequiresAGistId(string gistId)
    {
        GistQueryServiceHarness harness = new();

        ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Service.GetDetailAsync("token", "42", gistId));

        Assert.Equal("gistId", exception.ParamName);
        Assert.Empty(harness.Queries.Queries);
    }

    [Fact]
    public async Task GetDetail_LocallyDeletedGistIsNotFound()
    {
        GistQueryServiceHarness harness = new(static _ => new ScriptedGitHubResponse(Gist("g")));
        await harness.Journal.RecordDeleteAsync("42", "g");

        await Assert.ThrowsAsync<KeyNotFoundException>(() => harness.Service.GetDetailAsync(
            "token",
            "42",
            "g",
            QueryFetchPolicy.NetworkOnly));

        Assert.Empty(harness.Queries.Queries);
    }

    [Fact]
    public async Task GetDetail_IgnoresSavedChangesToOtherGists()
    {
        GistQueryServiceHarness harness = new(static _ => new ScriptedGitHubResponse(Gist("g", "server")));
        await harness.Journal.RecordDeleteAsync("42", "other");
        await harness.Journal.RecordUpsertAsync("84", "g", Gist("g", "other account"), isCreate: false);

        CachedResult<GitHubGist> result = await harness.Service.GetDetailAsync("token", "42", "g");

        Assert.Equal("server", result.Value!.Description);
        Assert.Single(harness.Queries.Queries);
    }

    [Theory]
    [InlineData(QueryFetchPolicy.StaleFirst)]
    [InlineData(QueryFetchPolicy.CacheFirst)]
    [InlineData(QueryFetchPolicy.RefreshInBackground)]
    public async Task GetDetail_ShowsASavedChangeWithoutAskingGitHub(QueryFetchPolicy fetchPolicy)
    {
        GistQueryServiceHarness harness = new(static _ => new ScriptedGitHubResponse(Gist("g", "server")));
        GitHubGist saved = Gist("g", "saved");
        await harness.Journal.RecordUpsertAsync("42", "g", saved, isCreate: false);

        CachedResult<GitHubGist> result = await harness.Service.GetDetailAsync("token", "42", "g", fetchPolicy);

        Assert.Same(saved, result.Value);
        Assert.Equal(CacheState.Stale, result.CacheState);
        Assert.Equal(DateTimeOffset.UnixEpoch.AddSeconds(1), result.FetchedAt);
        Assert.True(result.IsRefreshInProgress);
        Assert.Empty(harness.Queries.Queries);
    }

    [Fact]
    public async Task GetDetail_NetworkOnlyKeepsASavedChangeUntilGitHubMatches()
    {
        GistQueryServiceHarness harness = new(static _ => new ScriptedGitHubResponse(Gist("g", "server")));
        GitHubGist saved = Gist("g", "saved");
        await harness.Journal.RecordUpsertAsync("42", "g", saved, isCreate: false);

        CachedResult<GitHubGist> result = await harness.Service.GetDetailAsync(
            "token",
            "42",
            "g",
            QueryFetchPolicy.NetworkOnly);

        Assert.Same(saved, result.Value);
        Assert.Equal(CacheState.Fresh, result.CacheState);
        Assert.False(result.IsRefreshInProgress);
        Assert.Empty(harness.Journal.Removals);
    }

    [Fact]
    public async Task GetDetail_NetworkOnlyClearsASavedChangeOnceGitHubMatches()
    {
        GitHubGist server = Gist("g", "same", true, "a.txt", "b.txt");
        GistQueryServiceHarness harness = new(_ => new ScriptedGitHubResponse(server));
        await harness.Journal.RecordUpsertAsync("42", "g", Gist("g", "same", true, "a.txt", "b.txt"), isCreate: true);

        CachedResult<GitHubGist> result = await harness.Service.GetDetailAsync(
            "token",
            "42",
            "g",
            QueryFetchPolicy.NetworkOnly);

        Assert.Same(server, result.Value);
        Assert.Equal([("42", "g")], harness.Journal.Removals);
    }

    [Theory]
    [InlineData("saved", false, "server", false)]
    [InlineData("saved", true, "server", true)]
    [InlineData(null, false, "server", true)]
    [InlineData("same", false, "same", true)]
    public async Task GetDetail_NetworkOnlyComparesOnlyCompleteSavedFileContent(
        string? savedContent,
        bool savedIsTruncated,
        string serverContent,
        bool expectedCleared)
    {
        GitHubGist server = Gist("g", "same", true, "a.txt");
        server.Files["a.txt"].Content = serverContent;
        GitHubGist saved = Gist("g", "same", true, "a.txt");
        saved.Files["a.txt"].Content = savedContent;
        saved.Files["a.txt"].Truncated = savedIsTruncated;
        GistQueryServiceHarness harness = new(_ => new ScriptedGitHubResponse(server));
        await harness.Journal.RecordUpsertAsync("42", "g", saved, isCreate: false);

        CachedResult<GitHubGist> result = await harness.Service.GetDetailAsync(
            "token",
            "42",
            "g",
            QueryFetchPolicy.NetworkOnly);

        Assert.Equal(expectedCleared, harness.Journal.Removals.Count == 1);
        Assert.Same(expectedCleared ? server : saved, result.Value);
    }

    [Theory]
    [InlineData("other", true, "a.txt")]
    [InlineData("same", false, "a.txt")]
    [InlineData("same", true, "b.txt")]
    public async Task GetDetail_NetworkOnlyNeedsMatchingListDetails(
        string serverDescription,
        bool serverIsPublic,
        string serverFile)
    {
        GistQueryServiceHarness harness = new(_ => new ScriptedGitHubResponse(
            Gist("g", serverDescription, serverIsPublic, serverFile)));
        await harness.Journal.RecordUpsertAsync("42", "g", Gist("g", "same", true, "a.txt"), isCreate: false);

        await harness.Service.GetDetailAsync("token", "42", "g", QueryFetchPolicy.NetworkOnly);

        Assert.Empty(harness.Journal.Removals);
    }

    [Fact]
    public async Task GetDetail_ResultWithoutAValueIsReturnedUnchanged()
    {
        InvalidOperationException refreshError = new("Offline.");
        GistQueryServiceHarness harness = new(_ => new ScriptedGitHubResponse(
            null,
            CacheState.Miss,
            RefreshError: refreshError));
        await harness.Journal.RecordUpsertAsync("42", "g", Gist("g"), isCreate: false);

        CachedResult<GitHubGist> result = await harness.Service.GetDetailAsync(
            "token",
            "42",
            "g",
            QueryFetchPolicy.NetworkOnly);

        Assert.Null(result.Value);
        Assert.Equal(CacheState.Miss, result.CacheState);
        Assert.Same(refreshError, result.RefreshError);
        Assert.Single(harness.Journal.Entries("42"));
    }

    [Fact]
    public async Task GetDetail_WithoutSavedChangesReturnsGitHubsResult()
    {
        GitHubGist server = Gist("g");
        GistQueryServiceHarness harness = new(_ => new ScriptedGitHubResponse(
            server,
            CacheState.Stale,
            IsRefreshInProgress: true));

        CachedResult<GitHubGist> result = await harness.Service.GetDetailAsync("token", "42", "g");

        Assert.Same(server, result.Value);
        Assert.Equal(CacheState.Stale, result.CacheState);
        Assert.True(result.IsRefreshInProgress);
        Assert.Equal(1, harness.Journal.ReadCount);
    }
}
