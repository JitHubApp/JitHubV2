using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.Activation;
using JitHub.Core.Models.GitHub;
using JitHub.Core.Models.GitHub.Commits;
using JitHub.Core.Models.GitHub.Issues;
using JitHub.Core.Models.GitHub.PullRequests;
using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.Models.GitHub.Users;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.GitHub.Transport;
using JitHub.Core.Services.Me;
using JitHub.Core.Services.PullRequests;
using JitHub.Core.Tests.TestSupport;
using Xunit;

namespace JitHub.Core.Tests.Services.PullRequests;

/// <summary>
/// Checks how loading every page of a section ends and what it keeps.
/// <see cref="GitHubPullRequestQueryServicePageStateTests"/> checks how the
/// pages' states combine.
/// </summary>
public sealed class GitHubPullRequestQueryServiceSectionTests
{
    private const string RefreshFailed = "Refresh failed.";

    [Fact]
    public async Task FirstPageFailure_EndsTheSectionEmpty()
    {
        ScriptedGitHubQueryService queries = new(static _ => throw new HttpRequestException("offline"));

        PullRequestPagedSection<GitHubIssueComment> result = await LoadCommentsAsync(queries);

        Assert.Empty(result.Items);
        Assert.Equal(0, result.LoadedPageCount);
        Assert.Equal(PagedDataCompleteness.Partial, result.Completeness);
        Assert.Null(result.ApiLimit);
        Assert.Equal(
            new PullRequestSectionState(CacheState.Error, ErrorMessage: RefreshFailed, Completeness: PagedDataCompleteness.Partial),
            result.State);
        Assert.Single(queries.Queries);
    }

    [Fact]
    public async Task LaterPageFailure_KeepsTheEarlierPages()
    {
        ScriptedGitHubQueryService queries = new(static query => PullRequestQueryScript.PageNumber(query) == 1
            ? PullRequestQueryScript.SixtyFullPages(query)
            : throw new HttpRequestException("offline"));

        PullRequestPagedSection<GitHubIssueComment> result = await LoadCommentsAsync(queries);

        Assert.Equal(100, result.Items.Length);
        Assert.Equal(1, result.LoadedPageCount);
        Assert.Equal(PagedDataCompleteness.Partial, result.Completeness);
        Assert.Equal(
            new PullRequestSectionState(
                CacheState.Error,
                ErrorMessage: RefreshFailed,
                Completeness: PagedDataCompleteness.Partial,
                LoadedItemCount: 100),
            result.State);
    }

    [Fact]
    public async Task RefreshFailure_DropsTheSavedPageAndStops()
    {
        ScriptedGitHubQueryService queries = new(static query => query.IsRefresh
            ? throw new HttpRequestException("offline")
            : PullRequestQueryScript.SixtyFullPages(query) with { CacheState = CacheState.Stale });

        PullRequestPagedSection<GitHubIssueComment> result = await LoadCommentsAsync(queries);

        Assert.Empty(result.Items);
        Assert.Equal(0, result.LoadedPageCount);
        Assert.Equal(
            new PullRequestSectionState(CacheState.Error, ErrorMessage: RefreshFailed, Completeness: PagedDataCompleteness.Partial),
            result.State);
        Assert.Equal([false, true], queries.Queries.Select(static query => query.IsRefresh));
    }

    [Theory]
    [InlineData(CacheState.Stale, false)]
    [InlineData(CacheState.Miss, false)]
    [InlineData(CacheState.Fresh, true)]
    public async Task Refresh_ReplacesTheSavedPageAndItsState(CacheState savedState, bool refreshInProgress)
    {
        ScriptedGitHubQueryService queries = new(query => query.IsRefresh
            ? Comments(2, 3)
            : Comments(1, 2) with { CacheState = savedState, IsRefreshInProgress = refreshInProgress });

        PullRequestPagedSection<GitHubIssueComment> result = await LoadCommentsAsync(queries);

        Assert.Equal([2L, 3L], result.Items.Select(static comment => comment.Id));
        Assert.Equal(1, result.LoadedPageCount);
        Assert.Equal(new PullRequestSectionState(CacheState.Fresh, LoadedItemCount: 2), result.State);
    }

    [Fact]
    public async Task FreshSavedPage_IsNotRefreshed()
    {
        ScriptedGitHubQueryService queries = new(static _ => Comments(1));

        PullRequestPagedSection<GitHubIssueComment> result = await LoadCommentsAsync(queries);

        Assert.Equal([1L], result.Items.Select(static comment => comment.Id));
        Assert.Equal([false], queries.Queries.Select(static query => query.IsRefresh));
        Assert.Equal(PagedDataCompleteness.Complete, result.Completeness);
    }

    [Fact]
    public async Task FullPageThatAddsNothing_EndsTheSectionAsPartial()
    {
        ScriptedGitHubQueryService queries = new(static query =>
            new ScriptedGitHubResponse(PullRequestQueryScript.Items(typeof(GitHubIssueComment), 1, 100)));

        PullRequestPagedSection<GitHubIssueComment> result = await LoadCommentsAsync(queries);

        Assert.Equal(100, result.Items.Length);
        Assert.Equal(2, result.LoadedPageCount);
        Assert.Equal(PagedDataCompleteness.Partial, result.Completeness);
        Assert.Equal(
            new PullRequestSectionState(CacheState.Fresh, Completeness: PagedDataCompleteness.Partial, LoadedItemCount: 100),
            result.State);
        Assert.Equal(2, queries.Queries.Count);
    }

    [Fact]
    public async Task MissingPage_CountsAsAnEmptyPage()
    {
        ScriptedGitHubQueryService queries = new(static _ => new ScriptedGitHubResponse(null));

        PullRequestPagedSection<GitHubIssueComment> result = await LoadCommentsAsync(queries);

        Assert.Empty(result.Items);
        Assert.Equal(1, result.LoadedPageCount);
        Assert.Equal(new PullRequestSectionState(CacheState.Fresh), result.State);
    }

    [Fact]
    public async Task Comments_HaveNoItemLimit()
    {
        ScriptedGitHubQueryService queries = new(PullRequestQueryScript.SixtyFullPages);

        PullRequestPagedSection<GitHubIssueComment> result = await LoadCommentsAsync(queries);

        Assert.Equal(6000, result.Items.Length);
        Assert.Equal(PagedDataCompleteness.Complete, result.Completeness);
        Assert.Null(result.ApiLimit);
        Assert.Null(result.State.ApiLimit);
        Assert.Equal(61, result.LoadedPageCount);
    }

    [Fact]
    public async Task PullRequestList_StopsAtFiveThousandAndReportsEachPage()
    {
        ScriptedGitHubQueryService queries = new(PullRequestQueryScript.SixtyFullPages);
        List<PullRequestPagedSection<GitHubPullRequest>> published = [];

        PullRequestPagedSection<GitHubPullRequest> result = await CreateService(queries).GetAllPullRequestsAsync(
            "token", "42", "octo", "app", new GitHubPullRequestQueryOptions(), published.Add);

        Assert.Equal(5000, result.Items.Length);
        Assert.Equal(50, result.LoadedPageCount);
        Assert.Equal(PagedDataCompleteness.ApiLimited, result.Completeness);
        Assert.Equal(5000, result.ApiLimit);
        Assert.Equal(
            new PullRequestSectionState(
                CacheState.Fresh,
                Completeness: PagedDataCompleteness.ApiLimited,
                LoadedItemCount: 5000,
                ApiLimit: 5000),
            result.State);
        Assert.Equal(50, queries.Queries.Count);
        Assert.Equal(51, published.Count);
        Assert.Equal(
            Enumerable.Repeat(PagedDataCompleteness.Loading, 49).Append(PagedDataCompleteness.ApiLimited).Append(PagedDataCompleteness.ApiLimited),
            published.Select(static progress => progress.Completeness));
        Assert.Same(result, published[^1]);
    }

    [Theory]
    [InlineData("branches")]
    [InlineData("collaborators")]
    [InlineData("assignees")]
    [InlineData("labels")]
    [InlineData("milestones")]
    public async Task RepositoryMetadata_StopsAtFiveThousand(string list)
    {
        GitHubPullRequestQueryService service = CreateService(new ScriptedGitHubQueryService(PullRequestQueryScript.SixtyFullPages));

        (int Count, PagedDataCompleteness Completeness, int? ApiLimit, PullRequestSectionState State) result = list switch
        {
            "branches" => Summarize(await service.GetAllRepositoryBranchesAsync("token", "42", "octo", "app")),
            "collaborators" => Summarize(await service.GetAllRepositoryCollaboratorsAsync("token", "42", "octo", "app")),
            "assignees" => Summarize(await service.GetAllRepositoryAssigneesAsync("token", "42", "octo", "app")),
            "labels" => Summarize(await service.GetAllRepositoryLabelsAsync("token", "42", "octo", "app")),
            _ => Summarize(await service.GetAllRepositoryMilestonesAsync("token", "42", "octo", "app"))
        };

        (int, PagedDataCompleteness, int?, PullRequestSectionState) expected = (5000, PagedDataCompleteness.ApiLimited, 5000,
            new PullRequestSectionState(CacheState.Fresh, Completeness: PagedDataCompleteness.ApiLimited, LoadedItemCount: 5000, ApiLimit: 5000));
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Commits_StopAtTwoHundredFifty(bool refresh)
    {
        ScriptedGitHubQueryService queries = new(PullRequestQueryScript.SixtyFullPages);
        GitHubPullRequestQueryService service = CreateService(queries);

        PullRequestPagedSection<GitHubCommit> result = refresh
            ? await service.RefreshAllPullRequestCommitsAsync("token", "42", "octo", "app", 17)
            : await service.GetAllPullRequestCommitsAsync("token", "42", "octo", "app", 17);

        Assert.Equal(250, result.Items.Length);
        Assert.Equal("250", result.Items[^1].Sha);
        Assert.Equal(3, result.LoadedPageCount);
        Assert.Equal(PagedDataCompleteness.ApiLimited, result.Completeness);
        Assert.Equal(250, result.ApiLimit);
        Assert.Equal(
            new PullRequestSectionState(
                CacheState.Fresh,
                Completeness: PagedDataCompleteness.ApiLimited,
                LoadedItemCount: 250,
                ApiLimit: 250),
            result.State);
    }

    [Fact]
    public async Task PullRequestList_ReportsLoadingThenCompleteThenTheResult()
    {
        ScriptedGitHubQueryService queries = new(PullRequestQueryScript.TwoPages);
        List<(int Count, int Pages, PagedDataCompleteness Completeness, PagedDataCompleteness StateCompleteness)> published = [];

        PullRequestPagedSection<GitHubPullRequest> result = await CreateService(queries).GetAllPullRequestsAsync(
            "token",
            "42",
            "octo",
            "app",
            new GitHubPullRequestQueryOptions(),
            progress => published.Add((
                progress.Items.Length,
                progress.LoadedPageCount,
                progress.Completeness,
                progress.State.Completeness)));

        Assert.Equal(
            [
                (100, 1, PagedDataCompleteness.Loading, PagedDataCompleteness.Loading),
                (101, 2, PagedDataCompleteness.Complete, PagedDataCompleteness.Complete),
                (101, 2, PagedDataCompleteness.Complete, PagedDataCompleteness.Complete)
            ],
            published);
        Assert.Equal(101, result.Items.Length);
    }

    [Fact]
    public async Task PullRequestList_ReportsPartialWhenAPageAddsNothingOrFails()
    {
        ScriptedGitHubQueryService repeating = new(static _ =>
            new ScriptedGitHubResponse(PullRequestQueryScript.Items(typeof(GitHubPullRequest), 1, 100)));
        ScriptedGitHubQueryService failing = new(static query => PullRequestQueryScript.PageNumber(query) == 1
            ? PullRequestQueryScript.SixtyFullPages(query)
            : throw new HttpRequestException("offline"));
        List<PagedDataCompleteness> repeated = [];
        List<PagedDataCompleteness> failed = [];

        await CreateService(repeating).GetAllPullRequestsAsync(
            "token", "42", "octo", "app", new GitHubPullRequestQueryOptions(), progress => repeated.Add(progress.Completeness));
        await CreateService(failing).GetAllPullRequestsAsync(
            "token", "42", "octo", "app", new GitHubPullRequestQueryOptions(), progress => failed.Add(progress.Completeness));

        Assert.Equal(
            [PagedDataCompleteness.Loading, PagedDataCompleteness.Partial, PagedDataCompleteness.Partial],
            repeated);
        Assert.Equal([PagedDataCompleteness.Loading, PagedDataCompleteness.Partial], failed);
    }

    [Fact]
    public async Task LoadedReviews_KeepEveryReviewWithoutAnId()
    {
        ScriptedGitHubQueryService queries = new(static _ => new ScriptedGitHubResponse(new GitHubPullRequestReview[]
        {
            new() { Id = 0, State = "first" },
            new() { Id = 0, State = "second" },
            new() { Id = 1, State = "one" },
            new() { Id = 1, State = "same ID" },
            new() { Id = 2, State = "two" }
        }));
        ScriptedGitHubQueryService commentQueries = new(static _ => new ScriptedGitHubResponse(new GitHubPullRequestReviewComment[]
        {
            new() { Id = 0, Body = "first" },
            new() { Id = 0, Body = "second" },
            new() { Id = 3, Body = "three" },
            new() { Id = 3, Body = "same ID" }
        }));

        PullRequestPagedSection<GitHubPullRequestReview> reviews =
            await CreateService(queries).GetAllPullRequestReviewsAsync("token", "42", "octo", "app", 17);
        PullRequestPagedSection<GitHubPullRequestReviewComment> comments =
            await CreateService(commentQueries).GetAllPullRequestReviewCommentsAsync("token", "42", "octo", "app", 17);

        Assert.Equal(["first", "second", "one", "two"], reviews.Items.Select(static review => review.State));
        Assert.Equal(["first", "second", "three"], comments.Items.Select(static comment => comment.Body));
    }

    [Fact]
    public async Task RefreshedReviews_KeepOnlyTheFirstReviewWithoutAnId()
    {
        ScriptedGitHubQueryService queries = new(static _ => new ScriptedGitHubResponse(new GitHubPullRequestReview[]
        {
            new() { Id = 0, State = "first" },
            new() { Id = 0, State = "second" },
            new() { Id = 1, State = "one" }
        }));
        ScriptedGitHubQueryService commentQueries = new(static _ => new ScriptedGitHubResponse(new GitHubPullRequestReviewComment[]
        {
            new() { Id = 0, Body = "first" },
            new() { Id = 0, Body = "second" }
        }));

        PullRequestPagedSection<GitHubPullRequestReview> reviews =
            await CreateService(queries).RefreshAllPullRequestReviewsAsync("token", "42", "octo", "app", 17);
        PullRequestPagedSection<GitHubPullRequestReviewComment> comments =
            await CreateService(commentQueries).RefreshAllPullRequestReviewCommentsAsync("token", "42", "octo", "app", 17);

        Assert.Equal(["first", "one"], reviews.Items.Select(static review => review.State));
        Assert.Equal(["first"], comments.Items.Select(static comment => comment.Body));
    }

    [Fact]
    public async Task Sections_TellItemsApartByTheirOwnKeys()
    {
        GitHubPullRequestQueryService service = CreateService(new ScriptedGitHubQueryService(static query => query.ResultType switch
        {
            _ when query.ResultType == typeof(GitHubBranch[]) => new ScriptedGitHubResponse(new GitHubBranch[]
                { new() { Name = "main" }, new() { Name = "main" }, new() { Name = "Main" }, new() { Name = "" }, new() { Name = "" } }),
            _ when query.ResultType == typeof(GitHubActor[]) => new ScriptedGitHubResponse(new GitHubActor[]
                { new() { Id = 1, Login = "one" }, new() { Id = 1, Login = "same ID" }, new() { Login = "one" }, new() { Login = " " }, new() { Login = " " } }),
            _ when query.ResultType == typeof(GitHubLabel[]) => new ScriptedGitHubResponse(new GitHubLabel[]
                { new() { Id = 1, Name = "bug" }, new() { Id = 1, Name = "same ID" }, new() { Id = 2, Name = "bug" } }),
            _ when query.ResultType == typeof(GitHubMilestone[]) => new ScriptedGitHubResponse(new GitHubMilestone[]
                { new() { Number = 1, Title = "one" }, new() { Number = 1, Title = "same number" }, new() { Number = 2, Title = "one" } }),
            _ when query.ResultType == typeof(GitHubPullRequest[]) => new ScriptedGitHubResponse(new GitHubPullRequest[]
                { new() { Id = 1, Number = 7, Title = "seven" }, new() { Id = 2, Number = 7, Title = "same number" } }),
            _ when query.ResultType == typeof(GitHubCommitFile[]) => new ScriptedGitHubResponse(new GitHubCommitFile[]
                { new() { Filename = "a.cs", Status = "one" }, new() { Filename = "a.cs", Status = "same name" }, new() { Filename = "", Status = "x" }, new() { Filename = "", Status = "y" } }),
            _ when query.ResultType == typeof(GitHubCommit[]) => new ScriptedGitHubResponse(new GitHubCommit[]
                { new() { Sha = "abc", NodeId = "one" }, new() { Sha = "abc", NodeId = "same SHA" } }),
            _ when query.ResultType == typeof(GitHubIssueEvent[]) => new ScriptedGitHubResponse(new GitHubIssueEvent[]
                { new() { Id = 0, Event = "first" }, new() { Id = 0, Event = "second" }, new() { Id = 5, Event = "five" } }),
            _ => new ScriptedGitHubResponse(new GitHubReaction[]
                { new() { Id = 0, Content = "first" }, new() { Id = 0, Content = "second" }, new() { Id = 9, Content = "nine" } })
        }));

        Assert.Equal(["main", "Main", "", ""], (await service.GetAllRepositoryBranchesAsync("token", "42", "o", "r")).Items.Select(static item => item.Name));
        Assert.Equal(["one", "same ID", " ", " "], (await service.GetAllRepositoryCollaboratorsAsync("token", "42", "o", "r")).Items.Select(static item => item.Login));
        Assert.Equal(["one", "same ID", " ", " "], (await service.GetAllRepositoryAssigneesAsync("token", "42", "o", "r")).Items.Select(static item => item.Login));
        Assert.Equal(["bug", "same ID"], (await service.GetAllRepositoryLabelsAsync("token", "42", "o", "r")).Items.Select(static item => item.Name));
        Assert.Equal(["one", "one"], (await service.GetAllRepositoryMilestonesAsync("token", "42", "o", "r")).Items.Select(static item => item.Title));
        Assert.Equal(["seven"], (await service.GetAllPullRequestsAsync("token", "42", "o", "r", new GitHubPullRequestQueryOptions())).Items.Select(static item => item.Title));
        Assert.Equal(["one", "x", "y"], (await service.GetAllPullRequestFilesAsync("token", "42", "o", "r", 1)).Items.Select(static item => item.Status));
        Assert.Equal(["one"], (await service.GetAllPullRequestCommitsAsync("token", "42", "o", "r", 1)).Items.Select(static item => item.NodeId));
        Assert.Equal(["first", "five"], (await service.GetAllPullRequestTimelineEventsAsync("token", "42", "o", "r", 1)).Items.Select(static item => item.Event));
        Assert.Equal(["first", "nine"], (await service.GetAllPullRequestReactionsAsync("token", "42", "o", "r", 1)).Items.Select(static item => item.Content));
    }

    [Fact]
    public async Task RejectedSignIn_BecomesARefreshFailure()
    {
        ScriptedGitHubQueryService queries = new(static _ => throw new GitHubAuthenticationException("rejected"));

        PullRequestPagedSection<GitHubIssueComment> result = await LoadCommentsAsync(queries);

        Assert.Empty(result.Items);
        Assert.Equal(RefreshFailed, result.State.ErrorMessage);
        Assert.Equal(CacheState.Error, result.State.CacheState);
    }

    [Theory]
    [InlineData("")]
    [InlineData("anonymous")]
    public async Task MissingAccount_BecomesARefreshFailureWithoutAsking(string userId)
    {
        ScriptedGitHubQueryService queries = new(PullRequestQueryScript.Empty);
        GitHubPullRequestQueryService service = CreateService(queries);

        PullRequestPagedSection<GitHubIssueComment> comments =
            await service.GetAllPullRequestCommentsAsync("token", userId, "octo", "app", 17);
        PullRequestPagedSection<GitHubIssueComment> refreshed =
            await service.RefreshAllPullRequestCommentsAsync("token", userId, "octo", "app", 17);
        PullRequestPagedSection<GitHubLabel> labels =
            await service.GetAllRepositoryLabelsAsync("token", userId, "octo", "app");

        PullRequestSectionState failed =
            new(CacheState.Error, ErrorMessage: RefreshFailed, Completeness: PagedDataCompleteness.Partial);
        Assert.Equal(failed, comments.State);
        Assert.Equal(failed, refreshed.State);
        Assert.Equal(failed with { ApiLimit = 5000 }, labels.State);
        Assert.Equal(5000, labels.ApiLimit);
        Assert.Empty(queries.Queries);
    }

    [Fact]
    public async Task CancellationBeforeLoading_IsPassedOn()
    {
        ScriptedGitHubQueryService queries = new(PullRequestQueryScript.Empty);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CreateService(queries)
            .GetAllPullRequestCommentsAsync("token", "42", "octo", "app", 17, new CancellationToken(canceled: true)));

        Assert.Empty(queries.Queries);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancellationWhileLoading_IsPassedOn(bool duringRefresh)
    {
        ScriptedGitHubQueryService queries = new(query => query.IsRefresh == duringRefresh
            ? throw new OperationCanceledException()
            : Comments(1) with { CacheState = CacheState.Stale });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => LoadCommentsAsync(queries));
    }

    private static Task<PullRequestPagedSection<GitHubIssueComment>> LoadCommentsAsync(ScriptedGitHubQueryService queries) =>
        CreateService(queries).GetAllPullRequestCommentsAsync("token", "42", "octo", "app", 17);

    private static (int, PagedDataCompleteness, int?, PullRequestSectionState) Summarize<T>(PullRequestPagedSection<T> section)
        where T : class => (section.Items.Length, section.Completeness, section.ApiLimit, section.State);

    private static ScriptedGitHubResponse Comments(params long[] ids) =>
        new(ids.Select(static id => new GitHubIssueComment { Id = id }).ToArray());

    private static GitHubPullRequestQueryService CreateService(ScriptedGitHubQueryService queries) =>
        new(queries, new LaunchOptions());
}
