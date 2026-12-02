using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using JitHub.Core.Models.Activation;
using JitHub.Core.Models.GitHub;
using JitHub.Core.Services.GitHub;
using JitHub.Core.Services.PullRequests;
using JitHub.Core.Tests.TestSupport;
using Xunit;

namespace JitHub.Core.Tests.Services.PullRequests;

/// <summary>Checks exactly what each read, refresh and invalidation asks the shared query service for.</summary>
public sealed class GitHubPullRequestQueryServiceRequestTests
{
    private const string Token = "token";
    private const string User = "42";
    private const string Owner = "octo org";
    private const string Repository = "app+one";
    private const string RepositoryPath = "repos/octo%20org/app%2Bone";
    private const string PullRequestTag = "pr:octo org/app+one#17";
    private const string RepositoryTag = "repo:octo org/app+one";

    [Fact]
    public async Task PullRequestAndIssue_UseSavedDataFirst()
    {
        ScriptedGitHubQueryService queries = new(PullRequestQueryScript.Empty);
        GitHubPullRequestQueryService service = CreateService(queries);

        await service.GetPullRequestAsync(Token, User, Owner, Repository, 17);
        await service.GetPullRequestIssueAsync(Token, User, Owner, Repository, 17);

        Assert.Equal(
            [
                $"StaleFirst {RepositoryPath}/pulls/17 [pull-requests, pull-request-detail, {PullRequestTag}] Visible mutable -",
                $"StaleFirst {RepositoryPath}/issues/17 [pull-requests, pull-request-issue, {PullRequestTag}] Visible mutable -"
            ],
            queries.Queries.Select(PullRequestQueryScript.Describe));
    }

    [Theory]
    [InlineData("comments", "issues/17/comments?sort=created&direction=asc&", "pull-request-comments")]
    [InlineData("commits", "pulls/17/commits?", "pull-request-commits")]
    [InlineData("reviews", "pulls/17/reviews?", "pull-request-reviews")]
    [InlineData("review comments", "pulls/17/comments?", "pull-request-review-comments")]
    [InlineData("timeline", "issues/17/events?", "pull-request-timeline")]
    public async Task Pages_LimitTheirSizeAndAreVisiblePriority(string section, string path, string tag)
    {
        ScriptedGitHubQueryService queries = new(PullRequestQueryScript.Empty);
        GitHubPullRequestQueryService service = CreateService(queries);

        await ReadPageAsync(service, section, pageSize: 30, pageNumber: 1);
        await ReadPageAsync(service, section, pageSize: 250, pageNumber: 2);
        await ReadPageAsync(service, section, pageSize: 0, pageNumber: 0);

        string request = $"StaleFirst {RepositoryPath}/{path}";
        string details = $"[pull-requests, {tag}, {PullRequestTag}] Visible mutable -";
        Assert.Equal(
            [
                $"{request}per_page=30&page=1 {details}",
                $"{request}per_page=100&page=2 {details}",
                $"{request}per_page=1&page=1 {details}"
            ],
            queries.Queries.Select(PullRequestQueryScript.Describe));
    }

    [Fact]
    public async Task FilePages_AreVisiblePriorityOnlyForPageOne()
    {
        ScriptedGitHubQueryService queries = new(PullRequestQueryScript.Empty);
        GitHubPullRequestQueryService service = CreateService(queries);

        await ReadPageAsync(service, "files", pageSize: 30, pageNumber: 1);
        await ReadPageAsync(service, "files", pageSize: 250, pageNumber: 2);
        await ReadPageAsync(service, "files", pageSize: 0, pageNumber: 0);

        const string request = $"StaleFirst {RepositoryPath}/pulls/17/files?";
        const string tags = $"[pull-requests, pull-request-files, {PullRequestTag}]";
        Assert.Equal(
            [
                $"{request}per_page=30&page=1 {tags} Visible mutable -",
                $"{request}per_page=100&page=2 {tags} BackgroundRefresh mutable -",
                $"{request}per_page=1&page=1 {tags} BackgroundRefresh mutable -"
            ],
            queries.Queries.Select(PullRequestQueryScript.Describe));
    }

    [Fact]
    public async Task PullRequestList_SendsEveryFilterInOrder()
    {
        ScriptedGitHubQueryService queries = new(PullRequestQueryScript.Empty);
        GitHubPullRequestQueryOptions options = new()
        {
            State = "all",
            Sort = "created",
            Direction = "asc",
            Head = "octo org:feature/one",
            Base = "main+next"
        };

        await CreateService(queries).GetPullRequestsAsync(
            Token, User, Owner, Repository, options, pageSize: 50, pageNumber: 2);

        Assert.Equal(
            $"StaleFirst {RepositoryPath}/pulls?state=all&sort=created&direction=asc&per_page=50&page=2" +
            "&head=octo%20org%3Afeature%2Fone&base=main%2Bnext" +
            $" [pull-requests, pull-request-list, {RepositoryTag}] Visible mutable -",
            PullRequestQueryScript.Describe(Assert.Single(queries.Queries)));
    }

    [Theory]
    [InlineData("octo:topic", null, "&head=octo%3Atopic")]
    [InlineData(null, "main", "&base=main")]
    public async Task PullRequestList_SendsEachBranchFilterOnItsOwn(string? head, string? baseBranch, string expectedFilter)
    {
        ScriptedGitHubQueryService queries = new(PullRequestQueryScript.Empty);
        GitHubPullRequestQueryOptions options = new() { Head = head, Base = baseBranch };

        await CreateService(queries).GetPullRequestsAsync(Token, User, Owner, Repository, options, pageSize: 30);

        Assert.Equal(
            $"StaleFirst {RepositoryPath}/pulls?state=open&sort=updated&direction=desc&per_page=30&page=1{expectedFilter}" +
            $" [pull-requests, pull-request-list, {RepositoryTag}] Visible mutable -",
            PullRequestQueryScript.Describe(Assert.Single(queries.Queries)));
    }

    [Fact]
    public async Task PullRequestList_LeavesOutBlankBranchesAndLimitsThePage()
    {
        ScriptedGitHubQueryService queries = new(PullRequestQueryScript.Empty);
        GitHubPullRequestQueryService service = CreateService(queries);
        GitHubPullRequestQueryOptions options = new() { Head = " ", Base = string.Empty };

        await service.GetPullRequestsAsync(Token, User, Owner, Repository, options, pageSize: 500);
        await service.GetPullRequestsAsync(Token, User, Owner, Repository, options, pageSize: 0, pageNumber: 0);

        const string request = $"StaleFirst {RepositoryPath}/pulls?state=open&sort=updated&direction=desc";
        const string details = $"[pull-requests, pull-request-list, {RepositoryTag}] Visible mutable -";
        Assert.Equal(
            [$"{request}&per_page=100&page=1 {details}", $"{request}&per_page=1&page=1 {details}"],
            queries.Queries.Select(PullRequestQueryScript.Describe));
    }

    [Fact]
    public async Task AllPullRequests_RefreshSavedPagesWithTheSameFilters()
    {
        ScriptedGitHubQueryService queries = new(PullRequestQueryScript.TwoPagesSavedUntilRefreshed);
        GitHubPullRequestQueryOptions options = new() { State = "closed", Head = "octo:topic", Base = "main" };

        await CreateService(queries).GetAllPullRequestsAsync(Token, User, Owner, Repository, options);

        const string request = $"{RepositoryPath}/pulls?state=closed&sort=updated&direction=desc&per_page=100";
        const string tags = $"[pull-requests, pull-request-list, {RepositoryTag}]";
        Assert.Equal(
            [
                $"StaleFirst {request}&page=1&head=octo%3Atopic&base=main {tags} Visible mutable -",
                $"Refresh {request}&page=1&head=octo%3Atopic&base=main {tags} Visible mutable -",
                $"StaleFirst {request}&page=2&head=octo%3Atopic&base=main {tags} Visible mutable -",
                $"Refresh {request}&page=2&head=octo%3Atopic&base=main {tags} BackgroundRefresh mutable -"
            ],
            queries.Queries.Select(PullRequestQueryScript.Describe));
    }

    [Theory]
    [InlineData("files", "pulls/17/files?", "pull-request-files", "BackgroundRefresh")]
    [InlineData("comments", "issues/17/comments?sort=created&direction=asc&", "pull-request-comments", "Visible")]
    [InlineData("commits", "pulls/17/commits?", "pull-request-commits", "Visible")]
    [InlineData("reviews", "pulls/17/reviews?", "pull-request-reviews", "Visible")]
    [InlineData("review comments", "pulls/17/comments?", "pull-request-review-comments", "Visible")]
    [InlineData("timeline", "issues/17/events?", "pull-request-timeline", "Visible")]
    public async Task Sections_RefreshSavedPagesInTheBackground(
        string section,
        string path,
        string tag,
        string pageTwoPriority)
    {
        ScriptedGitHubQueryService queries = new(PullRequestQueryScript.TwoPagesSavedUntilRefreshed);

        await LoadSectionAsync(CreateService(queries), section);

        string request = $"{RepositoryPath}/{path}per_page=100";
        string tags = $"[pull-requests, {tag}, {PullRequestTag}]";
        Assert.Equal(
            [
                $"StaleFirst {request}&page=1 {tags} Visible mutable -",
                $"Refresh {request}&page=1 {tags} BackgroundRefresh mutable -",
                $"StaleFirst {request}&page=2 {tags} {pageTwoPriority} mutable -",
                $"Refresh {request}&page=2 {tags} BackgroundRefresh mutable -"
            ],
            queries.Queries.Select(PullRequestQueryScript.Describe));
    }

    [Theory]
    [InlineData("comments", "issues/17/comments?sort=created&direction=asc&", "pull-request-comments")]
    [InlineData("commits", "pulls/17/commits?", "pull-request-commits")]
    [InlineData("reviews", "pulls/17/reviews?", "pull-request-reviews")]
    [InlineData("review comments", "pulls/17/comments?", "pull-request-review-comments")]
    [InlineData("timeline", "issues/17/events?", "pull-request-timeline")]
    public async Task RefreshedSections_GetEveryPageFromGitHubAtVisiblePriority(string section, string path, string tag)
    {
        ScriptedGitHubQueryService queries = new(PullRequestQueryScript.TwoPages);

        await RefreshSectionAsync(CreateService(queries), section);

        string request = $"Refresh {RepositoryPath}/{path}per_page=100";
        string details = $"[pull-requests, {tag}, {PullRequestTag}] Visible mutable -";
        Assert.Equal(
            [$"{request}&page=1 {details}", $"{request}&page=2 {details}"],
            queries.Queries.Select(PullRequestQueryScript.Describe));
    }

    [Theory]
    [InlineData("pull request", "issues/17/reactions?", "pull-request-reactions", PullRequestTag)]
    [InlineData("comment", "issues/comments/701/reactions?", "pull-request-comment-reactions", "issue-comment:701")]
    [InlineData("review comment", "pulls/comments/702/reactions?", "pull-request-review-comment-reactions", "review-comment:702")]
    public async Task Reactions_RefreshSavedPagesInTheBackground(string target, string path, string tag, string itemTag)
    {
        ScriptedGitHubQueryService queries = new(PullRequestQueryScript.TwoPagesSavedUntilRefreshed);
        GitHubPullRequestQueryService service = CreateService(queries);

        await (target switch
        {
            "pull request" => service.GetAllPullRequestReactionsAsync(Token, User, Owner, Repository, 17),
            "comment" => service.GetAllPullRequestCommentReactionsAsync(Token, User, Owner, Repository, 701),
            _ => service.GetAllPullRequestReviewCommentReactionsAsync(Token, User, Owner, Repository, 702)
        });

        AssertBackgroundRefreshes(queries, $"{RepositoryPath}/{path}per_page=100", $"[pull-requests, {tag}, {itemTag}, {RepositoryTag}]");
    }

    [Theory]
    [InlineData("branches", "branches?", "pull-request-branches")]
    [InlineData("collaborators", "collaborators?", "pull-request-collaborators")]
    [InlineData("assignees", "assignees?", "pull-request-assignees")]
    [InlineData("labels", "labels?", "pull-request-labels")]
    [InlineData("milestones", "milestones?state=all&", "pull-request-milestones")]
    public async Task RepositoryMetadata_RefreshesSavedPagesInTheBackground(string metadata, string path, string tag)
    {
        ScriptedGitHubQueryService queries = new(PullRequestQueryScript.TwoPagesSavedUntilRefreshed);
        GitHubPullRequestQueryService service = CreateService(queries);

        await (metadata switch
        {
            "branches" => service.GetAllRepositoryBranchesAsync(Token, User, Owner, Repository),
            "collaborators" => service.GetAllRepositoryCollaboratorsAsync(Token, User, Owner, Repository),
            "assignees" => service.GetAllRepositoryAssigneesAsync(Token, User, Owner, Repository),
            "labels" => service.GetAllRepositoryLabelsAsync(Token, User, Owner, Repository),
            _ => (Task)service.GetAllRepositoryMilestonesAsync(Token, User, Owner, Repository)
        });

        AssertBackgroundRefreshes(
            queries,
            $"{RepositoryPath}/{path}per_page=100",
            $"[pull-requests, pull-request-metadata, {tag}, {RepositoryTag}]");
    }

    [Fact]
    public async Task Prefetch_ReadsThePullRequestAndItsFirstCommentsAtPrefetchPriority()
    {
        ScriptedGitHubQueryService queries = new(PullRequestQueryScript.TwoPages);

        await CreateService(queries).GetPullRequestPrefetchAsync(Token, User, Owner, Repository, 17);

        Assert.Equal(
            [
                $"StaleFirst {RepositoryPath}/pulls/17 [pull-requests, pull-request-detail, {PullRequestTag}] Prefetch mutable -",
                $"StaleFirst {RepositoryPath}/issues/17 [pull-requests, pull-request-issue, {PullRequestTag}] Prefetch mutable -",
                $"StaleFirst {RepositoryPath}/issues/17/comments?sort=created&direction=asc&per_page=100&page=1" +
                $" [pull-requests, pull-request-comments, {PullRequestTag}] Prefetch mutable -"
            ],
            queries.Queries.Select(PullRequestQueryScript.Describe));
    }

    [Fact]
    public async Task Capabilities_GetTheRepositoryPullRequestAndIssueFromGitHub()
    {
        ScriptedGitHubQueryService queries = new(PullRequestQueryScript.Empty);

        await CreateService(queries).RefreshPullRequestCapabilitiesAsync(Token, User, Owner, Repository, 17);

        Assert.Equal(
            [
                $"Refresh {RepositoryPath} [repository, repository-metadata, {RepositoryTag}] Visible repo-metadata -",
                $"Refresh {RepositoryPath}/pulls/17 [pull-requests, pull-request-detail, {PullRequestTag}] Visible mutable -",
                $"Refresh {RepositoryPath}/issues/17 [pull-requests, pull-request-issue, {PullRequestTag}] Visible mutable -"
            ],
            queries.Queries.Select(PullRequestQueryScript.Describe));
        Assert.Equal(
            [TimeSpan.FromHours(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5)],
            queries.Queries.Select(static query => query.Ttl));
    }

    [Fact]
    public async Task Queries_BelongToTheTrimmedAccount()
    {
        ScriptedGitHubQueryService queries = new(PullRequestQueryScript.Empty);

        await CreateService(queries).GetPullRequestAsync(Token, " 42 ", Owner, Repository, 17);

        RecordedGitHubQuery query = Assert.Single(queries.Queries);
        Assert.Equal(Token, query.AccessToken);
        Assert.Equal("42", query.UserId);
        Assert.Equal(HttpMethod.Get, query.Method);
        Assert.Equal(GitHubQueryKeys.Create("42", HttpMethod.Get, query.RelativePath), query.CacheKey);
        Assert.Equal(TimeSpan.FromMinutes(5), query.Ttl);
    }

    [Theory]
    [InlineData("")]
    [InlineData("current")]
    [InlineData("anonymous")]
    public async Task ReadsAndInvalidations_NeedAnAccount(string userId)
    {
        ScriptedGitHubQueryService queries = new(PullRequestQueryScript.Empty);
        GitHubPullRequestQueryService service = CreateService(queries);

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.GetPullRequestAsync(Token, userId, Owner, Repository, 17));
        await Assert.ThrowsAsync<ArgumentException>(
            () => service.GetPullRequestsAsync(Token, userId, Owner, Repository, new GitHubPullRequestQueryOptions(), 10));
        await Assert.ThrowsAsync<ArgumentException>(
            () => service.GetPullRequestCommentsAsync(Token, userId, Owner, Repository, 17, 10));
        await Assert.ThrowsAsync<ArgumentException>(
            () => service.RefreshPullRequestCapabilitiesAsync(Token, userId, Owner, Repository, 17));
        await Assert.ThrowsAsync<ArgumentException>(
            () => service.InvalidatePullRequestAsync(userId, Owner, Repository, 17));

        Assert.Empty(queries.Queries);
        Assert.Empty(queries.Invalidations);
    }

    [Fact]
    public async Task Invalidation_CoversThePullRequestAndRepositoryForTheAccount()
    {
        ScriptedGitHubQueryService queries = new(PullRequestQueryScript.Empty);

        await CreateService(queries).InvalidatePullRequestAsync(" 42 ", Owner, Repository, 17);

        (string? userId, IReadOnlyList<string> tags) = Assert.Single(queries.Invalidations);
        Assert.Equal("42", userId);
        Assert.Equal([PullRequestTag, RepositoryTag], tags);
        Assert.Empty(queries.Queries);
    }

    private static void AssertBackgroundRefreshes(ScriptedGitHubQueryService queries, string request, string tags) =>
        Assert.Equal(
            [
                $"StaleFirst {request}&page=1 {tags} Visible mutable -",
                $"Refresh {request}&page=1 {tags} BackgroundRefresh mutable -",
                $"StaleFirst {request}&page=2 {tags} BackgroundRefresh mutable -",
                $"Refresh {request}&page=2 {tags} BackgroundRefresh mutable -"
            ],
            queries.Queries.Select(PullRequestQueryScript.Describe));

    private static Task ReadPageAsync(GitHubPullRequestQueryService service, string section, int pageSize, int pageNumber) =>
        section switch
        {
            "comments" => service.GetPullRequestCommentsAsync(Token, User, Owner, Repository, 17, pageSize, pageNumber),
            "commits" => service.GetPullRequestCommitsAsync(Token, User, Owner, Repository, 17, pageSize, pageNumber),
            "reviews" => service.GetPullRequestReviewsAsync(Token, User, Owner, Repository, 17, pageSize, pageNumber),
            "review comments" => service.GetPullRequestReviewCommentsAsync(Token, User, Owner, Repository, 17, pageSize, pageNumber),
            "timeline" => service.GetPullRequestTimelineEventsAsync(Token, User, Owner, Repository, 17, pageSize, pageNumber),
            _ => service.GetPullRequestFilesAsync(Token, User, Owner, Repository, 17, pageSize, pageNumber)
        };

    private static Task LoadSectionAsync(GitHubPullRequestQueryService service, string section) =>
        section switch
        {
            "files" => service.GetAllPullRequestFilesAsync(Token, User, Owner, Repository, 17),
            "comments" => service.GetAllPullRequestCommentsAsync(Token, User, Owner, Repository, 17),
            "commits" => service.GetAllPullRequestCommitsAsync(Token, User, Owner, Repository, 17),
            "reviews" => service.GetAllPullRequestReviewsAsync(Token, User, Owner, Repository, 17),
            "review comments" => service.GetAllPullRequestReviewCommentsAsync(Token, User, Owner, Repository, 17),
            _ => service.GetAllPullRequestTimelineEventsAsync(Token, User, Owner, Repository, 17)
        };

    private static Task RefreshSectionAsync(GitHubPullRequestQueryService service, string section) =>
        section switch
        {
            "comments" => service.RefreshAllPullRequestCommentsAsync(Token, User, Owner, Repository, 17),
            "commits" => service.RefreshAllPullRequestCommitsAsync(Token, User, Owner, Repository, 17),
            "reviews" => service.RefreshAllPullRequestReviewsAsync(Token, User, Owner, Repository, 17),
            "review comments" => service.RefreshAllPullRequestReviewCommentsAsync(Token, User, Owner, Repository, 17),
            _ => service.RefreshAllPullRequestTimelineEventsAsync(Token, User, Owner, Repository, 17)
        };

    private static GitHubPullRequestQueryService CreateService(ScriptedGitHubQueryService queries) =>
        new(queries, new LaunchOptions());
}
