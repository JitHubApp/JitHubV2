using System;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub;
using JitHub.Core.Models.GitHub.Issues;
using JitHub.Core.Services.GitHub;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.Issues;
using JitHub.Core.Tests.TestSupport;
using Xunit;

namespace JitHub.Core.Tests.Services.Issues;

/// <summary>Checks exactly what each read and invalidation asks the shared query service for.</summary>
public sealed class GitHubIssueQueryServiceRequestTests
{
    private const string Token = "token";
    private const string User = "42";
    private const string Owner = "octo org";
    private const string Repository = "app+one";
    private const string RepositoryPath = "repos/octo%20org/app%2Bone";
    private const string IssueTag = "issue:octo org/app+one#17";
    private const string RepositoryTag = "repo:octo org/app+one";

    [Fact]
    public async Task IssueReads_SendTheExpectedRequests()
    {
        ScriptedGitHubQueryService queries = new(EmptyResponse);
        GitHubIssueQueryService service = new(queries);

        await service.GetIssueAsync(Token, User, Owner, Repository, 17);
        await service.RefreshIssueAsync(Token, User, Owner, Repository, 17);

        const string request = $"{RepositoryPath}/issues/17 [issues, issue-detail, {IssueTag}] Visible mutable -";
        Assert.Equal([$"StaleFirst {request}", $"Refresh {request}"], queries.Queries.Select(Describe));
    }

    [Fact]
    public async Task CommentAndEventPages_LimitTheirSizeAndAreVisiblePriorityOnlyForPageOne()
    {
        ScriptedGitHubQueryService queries = new(EmptyResponse);
        GitHubIssueQueryService service = new(queries);

        await service.GetIssueCommentsPageAsync(Token, User, Owner, Repository, 17, pageSize: 30);
        await service.GetIssueCommentsPageAsync(Token, User, Owner, Repository, 17, pageSize: 250, pageNumber: 2);
        await service.GetIssueCommentsPageAsync(Token, User, Owner, Repository, 17, pageSize: 0, pageNumber: 0);
        await service.GetIssueEventsPageAsync(Token, User, Owner, Repository, 17, pageSize: 30);
        await service.GetIssueEventsPageAsync(Token, User, Owner, Repository, 17, pageSize: 250, pageNumber: 2);
        await service.GetIssueEventsPageAsync(Token, User, Owner, Repository, 17, pageSize: 0, pageNumber: 0);

        const string comments = $"StaleFirst {RepositoryPath}/issues/17/comments?sort=created&direction=asc";
        const string commentTags = $"[issues, issue-comments, {IssueTag}]";
        const string events = $"StaleFirst {RepositoryPath}/issues/17/events?";
        const string eventTags = $"[issues, issue-timeline, {IssueTag}]";
        Assert.Equal(
            [
                $"{comments}&per_page=30&page=1 {commentTags} Visible mutable -",
                $"{comments}&per_page=100&page=2 {commentTags} BackgroundRefresh mutable -",
                $"{comments}&per_page=1&page=1 {commentTags} BackgroundRefresh mutable -",
                $"{events}per_page=30&page=1 {eventTags} Visible mutable -",
                $"{events}per_page=100&page=2 {eventTags} BackgroundRefresh mutable -",
                $"{events}per_page=1&page=1 {eventTags} BackgroundRefresh mutable -"
            ],
            queries.Queries.Select(Describe));
    }

    [Fact]
    public async Task Reactions_AskForTheGitHubMediaType()
    {
        ScriptedGitHubQueryService queries = new(EmptyResponse);
        GitHubIssueQueryService service = new(queries);

        await service.GetIssueReactionsAsync(Token, User, Owner, Repository, 17);
        await service.GetIssueCommentReactionsAsync(Token, User, Owner, Repository, 99);
        await service.GetAllIssueReactionsAsync(Token, User, Owner, Repository, 17);
        await service.GetAllIssueCommentReactionsAsync(Token, User, Owner, Repository, 99);

        const string issue =
            $"StaleFirst {RepositoryPath}/issues/17/reactions?per_page=100&page=1" +
            $" [issues, issue-reactions, {IssueTag}] Visible mutable application/vnd.github+json";
        const string comment =
            $"StaleFirst {RepositoryPath}/issues/comments/99/reactions?per_page=100&page=1" +
            $" [issues, issue-comment-reactions, {RepositoryTag}] Visible mutable application/vnd.github+json";
        Assert.Equal([issue, comment, issue, comment], queries.Queries.Select(Describe));
    }

    [Fact]
    public async Task ReactionRefreshes_AlsoAskForTheGitHubMediaType()
    {
        ScriptedGitHubQueryService queries = new(static query => query.IsRefresh
            ? EmptyResponse(query)
            : EmptyResponse(query) with { CacheState = CacheState.Stale });
        GitHubIssueQueryService service = new(queries);

        await service.GetAllIssueReactionsAsync(Token, User, Owner, Repository, 17);

        Assert.Equal([false, true], queries.Queries.Select(static query => query.IsRefresh));
        Assert.All(
            queries.Queries,
            static query => Assert.Equal("application/vnd.github+json", query.AcceptMediaType));
    }

    [Fact]
    public async Task RepositoryMetadata_UsesTheMetadataCachePolicy()
    {
        ScriptedGitHubQueryService queries = new(EmptyResponse);
        GitHubIssueQueryService service = new(queries);

        await service.GetRepositoryMetadataAsync(Token, User, Owner, Repository);

        const string details = $"[issues, issue-metadata, {RepositoryTag}] Visible repo-metadata -";
        Assert.Equal(
            [
                $"StaleFirst {RepositoryPath}/assignees?per_page=100&page=1 {details}",
                $"StaleFirst {RepositoryPath}/labels?per_page=100&page=1 {details}",
                $"StaleFirst {RepositoryPath}/milestones?state=all&per_page=100&page=1 {details}"
            ],
            queries.Queries.Select(Describe));
        Assert.All(queries.Queries, static query => Assert.Equal(TimeSpan.FromHours(1), query.Ttl));
    }

    [Fact]
    public async Task Prefetch_ReadsTheIssueAndItsFirstCommentsAtPrefetchPriority()
    {
        ScriptedGitHubQueryService queries = new(EmptyResponse);
        GitHubIssueQueryService service = new(queries);

        await service.GetIssuePrefetchAsync(Token, User, Owner, Repository, 17);

        Assert.Equal(
            [
                $"StaleFirst {RepositoryPath}/issues/17 [issues, issue-detail, {IssueTag}] Prefetch mutable -",
                $"StaleFirst {RepositoryPath}/issues/17/comments?sort=created&direction=asc&per_page=100&page=1" +
                $" [issues, issue-comments, {IssueTag}] Prefetch mutable -"
            ],
            queries.Queries.Select(Describe));
    }

    [Fact]
    public async Task IssueList_SendsEveryFilterInOrder()
    {
        ScriptedGitHubQueryService queries = new(EmptyResponse);
        GitHubIssueQueryService service = new(queries);
        GitHubIssueQueryOptions options = new()
        {
            State = "all",
            Sort = "created",
            Direction = "asc",
            Since = new DateTimeOffset(2026, 7, 1, 2, 30, 0, TimeSpan.FromHours(2)),
            Labels = "bug,help wanted",
            Milestone = "*",
            Assignee = "octo cat",
            Creator = "creator",
            Mentioned = "mentioned",
            Filter = "subscribed"
        };

        await service.GetIssuesPageAsync(Token, User, Owner, Repository, options, pageSize: 50, pageNumber: 2);

        Assert.Equal(
            $"StaleFirst {RepositoryPath}/issues?state=all&sort=created&direction=asc&per_page=50&page=2" +
            "&since=2026-07-01T00%3A30%3A00.0000000Z&labels=bug%2Chelp%20wanted&milestone=%2A&assignee=octo%20cat" +
            "&creator=creator&mentioned=mentioned&filter=subscribed" +
            $" [issues, issue-list, {RepositoryTag}] BackgroundRefresh mutable -",
            Describe(Assert.Single(queries.Queries)));
    }

    [Fact]
    public async Task IssueList_LeavesOutBlankFiltersAndLimitsThePage()
    {
        ScriptedGitHubQueryService queries = new(EmptyResponse);
        GitHubIssueQueryService service = new(queries);
        GitHubIssueQueryOptions options = new() { Labels = " ", Assignee = string.Empty };

        await service.GetIssuesPageAsync(Token, User, Owner, Repository, options, pageSize: 500);
        await service.GetIssuesPageAsync(Token, User, Owner, Repository, options, pageSize: 0, pageNumber: 0);

        const string path = $"StaleFirst {RepositoryPath}/issues?state=open&sort=updated&direction=desc";
        const string tags = $"[issues, issue-list, {RepositoryTag}]";
        Assert.Equal(
            [
                $"{path}&per_page=100&page=1 {tags} Visible mutable -",
                $"{path}&per_page=1&page=1 {tags} BackgroundRefresh mutable -"
            ],
            queries.Queries.Select(Describe));
    }

    [Fact]
    public async Task Queries_BelongToTheTrimmedAccount()
    {
        ScriptedGitHubQueryService queries = new(EmptyResponse);
        GitHubIssueQueryService service = new(queries);

        await service.GetIssueAsync(Token, " 42 ", Owner, Repository, 17);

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
        ScriptedGitHubQueryService queries = new(EmptyResponse);
        GitHubIssueQueryService service = new(queries);

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.GetIssueAsync(Token, userId, Owner, Repository, 17));
        await Assert.ThrowsAsync<ArgumentException>(
            () => service.InvalidateIssueAsync(userId, Owner, Repository, 17));
        await Assert.ThrowsAsync<ArgumentException>(
            () => service.InvalidateRepositoryIssuesAsync(userId, Owner, Repository));

        Assert.Empty(queries.Queries);
        Assert.Empty(queries.Invalidations);
    }

    [Fact]
    public async Task Invalidations_AreLimitedToTheAccount()
    {
        ScriptedGitHubQueryService queries = new(EmptyResponse);
        GitHubIssueQueryService service = new(queries);

        await service.InvalidateIssueAsync(" 42 ", Owner, Repository, 17);
        await service.InvalidateRepositoryIssuesAsync(User, Owner, Repository);

        Assert.Equal(2, queries.Invalidations.Count);
        Assert.All(queries.Invalidations, static invalidation => Assert.Equal("42", invalidation.UserId));
        Assert.Equal([IssueTag, RepositoryTag], queries.Invalidations[0].Tags);
        Assert.Equal([RepositoryTag], queries.Invalidations[1].Tags);
    }

    private static string Describe(RecordedGitHubQuery query) =>
        $"{(query.IsRefresh ? "Refresh" : query.FetchPolicy.ToString())} {query.RelativePath}" +
        $" [{string.Join(", ", query.Tags)}] {query.Priority} {query.ResourceKind} {query.AcceptMediaType ?? "-"}";

    private static ScriptedGitHubResponse EmptyResponse(RecordedGitHubQuery query) =>
        new(query.ResultType.IsArray
            ? Array.CreateInstance(query.ResultType.GetElementType()!, 0)
            : new GitHubIssue());
}
