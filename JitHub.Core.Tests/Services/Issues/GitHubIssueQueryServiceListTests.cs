using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub;
using JitHub.Core.Models.GitHub.Issues;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.GitHub.Transport;
using JitHub.Core.Services.Issues;
using JitHub.Core.Services.Me;
using JitHub.Core.Tests.TestSupport;
using Xunit;

namespace JitHub.Core.Tests.Services.Issues;

/// <summary>Checks how loading a repository's whole issue list ends, and what it keeps.</summary>
public sealed class GitHubIssueQueryServiceListTests
{
    private const string RefreshError =
        "JitHub could not refresh this content. Existing data is still available.";

    [Fact]
    public async Task FirstPageFailure_ReturnsAnEmptyPartialList()
    {
        ScriptedGitHubQueryService queries = new(static _ => throw new HttpRequestException("offline"));

        IssuePagedSection<GitHubIssue> result = await LoadAsync(queries);

        Assert.Empty(result.Items);
        Assert.Equal(
            new IssueSectionState(
                CacheState.Miss,
                ErrorMessage: RefreshError,
                Completeness: PagedDataCompleteness.Partial),
            result.State);
        Assert.Single(queries.Queries);
    }

    [Fact]
    public async Task LaterPageFailure_KeepsTheEarlierPages()
    {
        ScriptedGitHubQueryService queries = new(static query => IsPage(query, 1)
            ? Page(Issues(1, 100))
            : throw new HttpRequestException("offline"));

        IssuePagedSection<GitHubIssue> result = await LoadAsync(queries);

        Assert.Equal(100, result.Items.Length);
        Assert.Equal(
            new IssueSectionState(
                CacheState.Fresh,
                ErrorMessage: RefreshError,
                Completeness: PagedDataCompleteness.Partial,
                LoadedItemCount: 100,
                LoadedPageCount: 1),
            result.State);
        Assert.Equal(2, queries.Queries.Count);
    }

    [Fact]
    public async Task RefreshFailure_KeepsTheSavedPageAndStops()
    {
        ScriptedGitHubQueryService queries = new(static query => query.IsRefresh
            ? throw new HttpRequestException("offline")
            : Page(Issues(1, 100)) with { CacheState = CacheState.Stale });

        IssuePagedSection<GitHubIssue> result = await LoadAsync(queries);

        Assert.Equal(100, result.Items.Length);
        Assert.Equal(
            new IssueSectionState(
                CacheState.Stale,
                ErrorMessage: RefreshError,
                Completeness: PagedDataCompleteness.Partial,
                LoadedItemCount: 100,
                LoadedPageCount: 1),
            result.State);
        Assert.Equal([false, true], queries.Queries.Select(static query => query.IsRefresh));
    }

    [Fact]
    public async Task Refresh_ReplacesTheSavedPageAndStillReportsThatARefreshWasRunning()
    {
        ScriptedGitHubQueryService queries = new(static query => query.IsRefresh
            ? Page(Issues(2, 2))
            : Page(Issues(1, 2)) with { IsRefreshInProgress = true });
        List<(int[] Numbers, IssueSectionState State)> published = [];

        IssuePagedSection<GitHubIssue> result = await LoadProgressivelyAsync(queries, published);

        IssueSectionState loading = new(
            CacheState.Fresh,
            Completeness: PagedDataCompleteness.Loading,
            LoadedItemCount: 2,
            LoadedPageCount: 1);
        Assert.Equal([2, 3], result.Items.Select(static issue => issue.Number));
        Assert.Equal(
            loading with { IsRefreshInProgress = true, Completeness = PagedDataCompleteness.Complete },
            result.State);
        Assert.Equal(3, published.Count);
        Assert.Equal([1, 2], published[0].Numbers);
        Assert.Equal(loading with { IsRefreshInProgress = true }, published[0].State);
        Assert.Equal([2, 3], published[1].Numbers);
        Assert.Equal(loading, published[1].State);
        Assert.Equal([2, 3], published[2].Numbers);
        Assert.Equal(result.State, published[2].State);
    }

    [Fact]
    public async Task ErrorSavedWithAPage_IsShownWhileLoadingButNotAtTheEnd()
    {
        ScriptedGitHubQueryService queries = new(static _ =>
            Page(Issues(1, 1)) with { RefreshError = new HttpRequestException("offline") });
        List<(int[] Numbers, IssueSectionState State)> published = [];

        IssuePagedSection<GitHubIssue> result = await LoadProgressivelyAsync(queries, published);

        Assert.Equal(2, published.Count);
        Assert.Equal(RefreshError, published[0].State.ErrorMessage);
        Assert.Null(published[1].State.ErrorMessage);
        Assert.Null(result.State.ErrorMessage);
        Assert.Equal(PagedDataCompleteness.Complete, result.State.Completeness);
    }

    [Fact]
    public async Task PageWithOnlyPullRequests_DoesNotEndTheList()
    {
        ScriptedGitHubQueryService queries = new(static query => IsPage(query, 1)
            ? Page(Issues(1, 100, pullRequests: true))
            : Page(Issues(101, 1)));

        IssuePagedSection<GitHubIssue> result = await LoadAsync(queries);

        Assert.Equal(101, Assert.Single(result.Items).Number);
        Assert.Equal(PagedDataCompleteness.Complete, result.State.Completeness);
        Assert.Equal(2, result.State.LoadedPageCount);
    }

    [Fact]
    public async Task FullPageThatAddsNoIssues_EndsTheListAsPartial()
    {
        ScriptedGitHubQueryService queries = new(static _ => Page(Issues(1, 100)));

        IssuePagedSection<GitHubIssue> result = await LoadAsync(queries);

        Assert.Equal(100, result.Items.Length);
        Assert.Null(result.State.ErrorMessage);
        Assert.Equal(PagedDataCompleteness.Partial, result.State.Completeness);
        Assert.Equal(2, result.State.LoadedPageCount);
        Assert.Equal(2, queries.Queries.Count);
    }

    [Fact]
    public async Task List_StopsAtFiftyPages()
    {
        ScriptedGitHubQueryService queries = new(static query =>
            Page(Issues(((PageNumber(query) - 1) * 100) + 1, 100)));

        IssuePagedSection<GitHubIssue> result = await LoadAsync(queries);

        Assert.Equal(5000, result.Items.Length);
        Assert.Equal(PagedDataCompleteness.ApiLimited, result.State.Completeness);
        Assert.Equal(50, result.State.LoadedPageCount);
        Assert.Equal(50, queries.Queries.Count);
    }

    [Fact]
    public async Task ShortFiftiethPage_IsComplete()
    {
        ScriptedGitHubQueryService queries = new(static query =>
        {
            int page = PageNumber(query);
            return Page(Issues(((page - 1) * 100) + 1, page == 50 ? 99 : 100));
        });

        IssuePagedSection<GitHubIssue> result = await LoadAsync(queries);

        Assert.Equal(4999, result.Items.Length);
        Assert.Equal(PagedDataCompleteness.Complete, result.State.Completeness);
        Assert.Equal(50, result.State.LoadedPageCount);
    }

    [Fact]
    public async Task Duplicates_AreFoundByIdOrByNumberWhenThereIsNoId()
    {
        ScriptedGitHubQueryService queries = new(static _ => Page(
        [
            new GitHubIssue { Id = 7, Number = 1 },
            new GitHubIssue { Id = 7, Number = 2 },
            new GitHubIssue { Number = 3 },
            new GitHubIssue { Number = 3 },
            new GitHubIssue { Number = 4 }
        ]));

        IssuePagedSection<GitHubIssue> result = await LoadAsync(queries);

        Assert.Equal([1, 3, 4], result.Items.Select(static issue => issue.Number));
    }

    [Fact]
    public async Task MissingPageContent_IsAnEmptyCompleteList()
    {
        ScriptedGitHubQueryService queries = new(static _ => new ScriptedGitHubResponse(null));

        IssuePagedSection<GitHubIssue> result = await LoadAsync(queries);

        Assert.Empty(result.Items);
        Assert.Equal(PagedDataCompleteness.Complete, result.State.Completeness);
        Assert.Equal(1, result.State.LoadedPageCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RejectedSignIn_IsPassedOn(bool duringRefresh)
    {
        ScriptedGitHubQueryService queries = new(query => query.IsRefresh == duringRefresh
            ? throw new GitHubAuthenticationException("rejected")
            : Page(Issues(1, 1)) with { CacheState = CacheState.Stale });

        await Assert.ThrowsAsync<GitHubAuthenticationException>(() => LoadAsync(queries));
    }

    [Fact]
    public async Task PublishedItems_AreCopies()
    {
        ScriptedGitHubQueryService queries = new(static _ => Page(Issues(1, 1)));
        GitHubIssueQueryService service = new(queries);

        IssuePagedSection<GitHubIssue> result = await service.GetAllIssuesProgressivelyAsync(
            "token",
            "42",
            "octo",
            "app",
            new GitHubIssueQueryOptions(),
            static (progress, _) =>
            {
                Array.Clear(progress.Items);
                return Task.CompletedTask;
            });

        Assert.Equal(1, Assert.Single(result.Items).Number);
    }

    [Fact]
    public async Task SinglePage_LeavesOutPullRequestsAndKeepsTheCacheDetails()
    {
        HttpRequestException refreshError = new("offline");
        ScriptedGitHubQueryService queries = new(_ => Page(
            [.. Issues(1, 1), .. Issues(2, 1, pullRequests: true)]) with
        {
            CacheState = CacheState.Stale,
            IsRefreshInProgress = true,
            RefreshError = refreshError
        });
        GitHubIssueQueryService service = new(queries);

        CachedResult<GitHubIssue[]> result = await service.GetIssuesPageAsync(
            "token", "42", "octo", "app", new GitHubIssueQueryOptions(), pageSize: 30);

        Assert.Equal(1, Assert.Single(result.Value!).Number);
        Assert.Equal(CacheState.Stale, result.CacheState);
        Assert.True(result.IsRefreshInProgress);
        Assert.Same(refreshError, result.RefreshError);
        Assert.Single(queries.Queries);
    }

    private static Task<IssuePagedSection<GitHubIssue>> LoadAsync(ScriptedGitHubQueryService queries) =>
        new GitHubIssueQueryService(queries).GetAllIssuesAsync(
            "token", "42", "octo", "app", new GitHubIssueQueryOptions());

    private static Task<IssuePagedSection<GitHubIssue>> LoadProgressivelyAsync(
        ScriptedGitHubQueryService queries,
        List<(int[] Numbers, IssueSectionState State)> published) =>
        new GitHubIssueQueryService(queries).GetAllIssuesProgressivelyAsync(
            "token",
            "42",
            "octo",
            "app",
            new GitHubIssueQueryOptions(),
            (progress, _) =>
            {
                published.Add((progress.Items.Select(static issue => issue.Number).ToArray(), progress.State));
                return Task.CompletedTask;
            });

    private static GitHubIssue[] Issues(int firstNumber, int count, bool pullRequests = false) =>
        Enumerable.Range(firstNumber, count)
            .Select(number => new GitHubIssue
            {
                Id = number,
                Number = number,
                PullRequest = pullRequests ? new GitHubIssuePullRequestMarker() : null
            })
            .ToArray();

    private static ScriptedGitHubResponse Page(GitHubIssue[] issues) => new(issues);

    private static bool IsPage(RecordedGitHubQuery query, int page) => PageNumber(query) == page;

    private static int PageNumber(RecordedGitHubQuery query) =>
        int.Parse(query.RelativePath[(query.RelativePath.LastIndexOf('=') + 1)..]);
}
