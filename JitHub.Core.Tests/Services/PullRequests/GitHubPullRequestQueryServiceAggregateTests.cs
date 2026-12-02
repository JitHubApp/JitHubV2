using System;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.Activation;
using JitHub.Core.Models.GitHub.Issues;
using JitHub.Core.Models.GitHub.PullRequests;
using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.Me;
using JitHub.Core.Services.PullRequests;
using JitHub.Core.Tests.TestSupport;
using Xunit;

namespace JitHub.Core.Tests.Services.PullRequests;

/// <summary>
/// Checks the reads that combine a pull request with its issue and sections,
/// and what they do when part of the data is missing or fails.
/// </summary>
public sealed class GitHubPullRequestQueryServiceAggregateTests
{
    private const string RefreshFailed = "Refresh failed.";
    private const string RefreshError =
        "JitHub could not refresh this content. Existing data is still available.";

    private static readonly PullRequestSectionState Failed = new(CacheState.Miss, ErrorMessage: RefreshFailed);

    [Fact]
    public async Task Overview_IsMissingWithoutAPullRequest()
    {
        ScriptedGitHubQueryService missing = new(static query => query.ResultType == typeof(GitHubPullRequest)
            ? new ScriptedGitHubResponse(null)
            : PullRequestQueryScript.Empty(query));
        ScriptedGitHubQueryService failing = new(static query => query.ResultType == typeof(GitHubPullRequest)
            ? throw new HttpRequestException("offline")
            : PullRequestQueryScript.Empty(query));

        Assert.Null(await CreateService(missing).GetPullRequestOverviewAsync("token", "42", "octo", "app", 17));
        Assert.Null(await CreateService(failing).GetPullRequestOverviewAsync("token", "42", "octo", "app", 17));
        Assert.Equal(2, missing.Queries.Count);
        Assert.Equal(2, failing.Queries.Count);
    }

    [Fact]
    public async Task Overview_KeepsThePullRequestWhenTheIssueFails()
    {
        ScriptedGitHubQueryService queries = new(static query => query.ResultType == typeof(GitHubPullRequest)
            ? new ScriptedGitHubResponse(new GitHubPullRequest { Number = 17 }, CacheState.Stale, IsRefreshInProgress: true)
            : throw new HttpRequestException("offline"));

        PullRequestOverviewAggregate? overview =
            await CreateService(queries).GetPullRequestOverviewAsync("token", "42", "octo", "app", 17);

        Assert.NotNull(overview);
        Assert.Equal(17, overview.PullRequest.Number);
        Assert.Null(overview.Issue);
        Assert.Equal(new PullRequestSectionState(CacheState.Stale, IsRefreshInProgress: true), overview.PullRequestState);
        Assert.Equal(Failed, overview.IssueState);
    }

    [Fact]
    public async Task Overview_ShowsSavedRefreshErrors()
    {
        ScriptedGitHubQueryService queries = new(static query => query.ResultType == typeof(GitHubPullRequest)
            ? new ScriptedGitHubResponse(new GitHubPullRequest(), RefreshError: new HttpRequestException("offline"))
            : new ScriptedGitHubResponse(null, CacheState.Miss));

        PullRequestOverviewAggregate? overview =
            await CreateService(queries).GetPullRequestOverviewAsync("token", "42", "octo", "app", 17);

        Assert.NotNull(overview);
        Assert.Equal(new PullRequestSectionState(CacheState.Fresh, ErrorMessage: RefreshError), overview.PullRequestState);
        Assert.Null(overview.Issue);
        Assert.Equal(new PullRequestSectionState(CacheState.Miss), overview.IssueState);
    }

    [Fact]
    public async Task Overview_IsMissingWithoutAnAccount()
    {
        ScriptedGitHubQueryService queries = new(PullRequestQueryScript.Empty);

        Assert.Null(await CreateService(queries).GetPullRequestOverviewAsync("token", "", "octo", "app", 17));
        Assert.Null(await CreateService(queries).GetPullRequestDetailAsync("token", "", "octo", "app", 17));
        Assert.Null(await CreateService(queries).GetPullRequestPrefetchAsync("token", "", "octo", "app", 17));
        Assert.Empty(queries.Queries);
    }

    [Fact]
    public async Task Overview_PassesCancellationOn()
    {
        ScriptedGitHubQueryService queries = new(PullRequestQueryScript.Empty);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CreateService(queries)
            .GetPullRequestOverviewAsync("token", "42", "octo", "app", 17, new CancellationToken(canceled: true)));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CreateService(queries)
            .GetPullRequestPrefetchAsync("token", "42", "octo", "app", 17, new CancellationToken(canceled: true)));
    }

    [Fact]
    public async Task Detail_ReadsNothingElseWithoutAPullRequest()
    {
        ScriptedGitHubQueryService queries = new(static query => query.ResultType == typeof(GitHubPullRequest)
            ? new ScriptedGitHubResponse(null)
            : PullRequestQueryScript.TwoPages(query));

        Assert.Null(await CreateService(queries).GetPullRequestDetailAsync("token", "42", "octo", "app", 17));
        Assert.Null(await CreateService(queries).GetPullRequestConversationAsync("token", "42", "octo", "app", 17));
        Assert.Equal(4, queries.Queries.Count);
    }

    [Fact]
    public async Task Detail_CombinesEverySection()
    {
        ScriptedGitHubQueryService queries = new(static query => query.ResultType.IsArray
            ? PullRequestQueryScript.TwoPages(query)
            : query.ResultType == typeof(GitHubPullRequest)
                ? new ScriptedGitHubResponse(new GitHubPullRequest { Number = 17 }, CacheState.Stale)
                : new ScriptedGitHubResponse(new GitHubIssue { Number = 17 }));

        PullRequestDetailAggregate? detail =
            await CreateService(queries).GetPullRequestDetailAsync("token", "42", "octo", "app", 17);

        PullRequestSectionState complete = new(CacheState.Fresh, LoadedItemCount: 101);
        Assert.NotNull(detail);
        Assert.Equal(17, detail.PullRequest.Number);
        Assert.Equal(17, detail.Issue!.Number);
        Assert.Equal(new PullRequestSectionState(CacheState.Stale), detail.PullRequestState);
        Assert.Equal(new PullRequestSectionState(CacheState.Fresh), detail.IssueState);
        Assert.Equal(
            [101, 101, 101, 101, 101, 101],
            new[]
            {
                detail.Comments.Length,
                detail.Commits.Length,
                detail.Reviews.Length,
                detail.ReviewComments.Length,
                detail.TimelineEvents.Length,
                detail.ChangedFiles.Length
            });
        Assert.Equal(complete, detail.CommentsState);
        Assert.Equal(complete with { ApiLimit = 250 }, detail.CommitsState);
        Assert.Equal(complete, detail.ReviewsState);
        Assert.Equal(complete, detail.ReviewCommentsState);
        Assert.Equal(complete, detail.TimelineState);
        Assert.Equal(complete, detail.ChangedFilesState);
        Assert.Equal(14, queries.Queries.Count);
    }

    [Fact]
    public async Task Detail_KeepsThePullRequestWhenSectionsFail()
    {
        ScriptedGitHubQueryService queries = new(static query => query.ResultType.IsArray
            ? throw new HttpRequestException("offline")
            : PullRequestQueryScript.Empty(query));

        PullRequestDetailAggregate? detail =
            await CreateService(queries).GetPullRequestDetailAsync("token", "42", "octo", "app", 17);

        PullRequestSectionState failed = new(CacheState.Error, ErrorMessage: RefreshFailed, Completeness: PagedDataCompleteness.Partial);
        Assert.NotNull(detail);
        Assert.All(
            new Array[] { detail.Comments, detail.Commits, detail.Reviews, detail.ReviewComments, detail.TimelineEvents, detail.ChangedFiles },
            static items => Assert.Empty(items));
        Assert.Equal(failed, detail.CommentsState);
        Assert.Equal(failed with { ApiLimit = 250 }, detail.CommitsState);
        Assert.Equal(failed, detail.ReviewsState);
        Assert.Equal(failed, detail.ReviewCommentsState);
        Assert.Equal(failed, detail.TimelineState);
        Assert.Equal(failed, detail.ChangedFilesState);
    }

    [Fact]
    public async Task Conversation_CombinesThePullRequestIssueAndEveryComment()
    {
        ScriptedGitHubQueryService queries = new(static query => query.ResultType.IsArray
            ? PullRequestQueryScript.TwoPages(query) with { IsRefreshInProgress = PullRequestQueryScript.PageNumber(query) == 2 }
            : PullRequestQueryScript.Empty(query));

        PullRequestConversationAggregate? conversation =
            await CreateService(queries).GetPullRequestConversationAsync("token", "42", "octo", "app", 17);

        Assert.NotNull(conversation);
        Assert.NotNull(conversation.Issue);
        Assert.Equal(101, conversation.Comments.Length);
        Assert.Equal(new PullRequestSectionState(CacheState.Fresh), conversation.PullRequestState);
        Assert.Equal(new PullRequestSectionState(CacheState.Fresh), conversation.IssueState);
        Assert.Equal(
            new PullRequestSectionState(CacheState.Fresh, IsRefreshInProgress: true, LoadedItemCount: 101),
            conversation.CommentsState);
        Assert.All(
            queries.Queries.Skip(2),
            static query => Assert.Contains("/issues/17/comments?", query.RelativePath, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Prefetch_NeedsOnlyThePullRequest()
    {
        ScriptedGitHubQueryService queries = new(static query => query.ResultType == typeof(GitHubPullRequest)
            ? new ScriptedGitHubResponse(new GitHubPullRequest { Number = 17 })
            : query.ResultType == typeof(GitHubIssue)
                ? new ScriptedGitHubResponse(null, CacheState.Miss)
                : throw new HttpRequestException("offline"));
        ScriptedGitHubQueryService missing = new(static query => query.ResultType == typeof(GitHubPullRequest)
            ? throw new HttpRequestException("offline")
            : PullRequestQueryScript.TwoPages(query));

        PullRequestConversationAggregate? prefetch =
            await CreateService(queries).GetPullRequestPrefetchAsync("token", "42", "octo", "app", 17);

        Assert.NotNull(prefetch);
        Assert.Equal(17, prefetch.PullRequest.Number);
        Assert.Null(prefetch.Issue);
        Assert.Empty(prefetch.Comments);
        Assert.Equal(new PullRequestSectionState(CacheState.Fresh), prefetch.PullRequestState);
        Assert.Equal(new PullRequestSectionState(CacheState.Miss), prefetch.IssueState);
        Assert.Equal(Failed, prefetch.CommentsState);
        Assert.Null(await CreateService(missing).GetPullRequestPrefetchAsync("token", "42", "octo", "app", 17));
        Assert.Equal(3, missing.Queries.Count);
    }

    [Fact]
    public async Task Prefetch_KeepsOnlyTheFirstCommentPage()
    {
        ScriptedGitHubQueryService queries = new(static query => query.ResultType.IsArray
            ? PullRequestQueryScript.TwoPages(query) with { CacheState = CacheState.Stale }
            : PullRequestQueryScript.Empty(query));

        PullRequestConversationAggregate? prefetch =
            await CreateService(queries).GetPullRequestPrefetchAsync("token", "42", "octo", "app", 17);

        Assert.NotNull(prefetch);
        Assert.Equal(100, prefetch.Comments.Length);
        Assert.Equal(new PullRequestSectionState(CacheState.Stale), prefetch.CommentsState);
        Assert.Equal(3, queries.Queries.Count);
    }

    [Theory]
    [InlineData("repository")]
    [InlineData("pull request")]
    [InlineData("issue")]
    public async Task Capabilities_AreMissingWhenAnyPartIsMissing(string missingPart)
    {
        ScriptedGitHubQueryService queries = new(query =>
            (missingPart, query.ResultType) switch
            {
                ("repository", Type type) when type == typeof(GitHubRepository) => new ScriptedGitHubResponse(null),
                ("pull request", Type type) when type == typeof(GitHubPullRequest) => new ScriptedGitHubResponse(null),
                ("issue", Type type) when type == typeof(GitHubIssue) => new ScriptedGitHubResponse(null),
                _ => PullRequestQueryScript.Empty(query)
            });

        Assert.Null(await CreateService(queries).RefreshPullRequestCapabilitiesAsync("token", "42", "octo", "app", 17));
        Assert.Equal(3, queries.Queries.Count);
    }

    [Fact]
    public async Task Capabilities_UseWhatGitHubReturns()
    {
        GitHubRepository repository = new() { Name = "app" };
        GitHubPullRequest pullRequest = new() { Number = 17 };
        GitHubIssue issue = new() { Number = 17, Locked = true };
        ScriptedGitHubQueryService queries = new(query => new ScriptedGitHubResponse(
            query.ResultType == typeof(GitHubRepository) ? repository
            : query.ResultType == typeof(GitHubPullRequest) ? pullRequest
            : issue,
            CacheState.Stale));

        PullRequestCapabilitySnapshot? snapshot =
            await CreateService(queries).RefreshPullRequestCapabilitiesAsync("token", "42", "octo", "app", 17);

        Assert.NotNull(snapshot);
        Assert.Same(repository, snapshot.Repository);
        Assert.Same(pullRequest, snapshot.PullRequest);
        Assert.Same(issue, snapshot.Issue);
    }

    [Fact]
    public async Task Capabilities_PassFailuresOn()
    {
        ScriptedGitHubQueryService queries = new(static query => query.ResultType == typeof(GitHubIssue)
            ? throw new HttpRequestException("offline")
            : PullRequestQueryScript.Empty(query));

        await Assert.ThrowsAsync<HttpRequestException>(
            () => CreateService(queries).RefreshPullRequestCapabilitiesAsync("token", "42", "octo", "app", 17));
        Assert.Equal(3, queries.Queries.Count);
    }

    private static GitHubPullRequestQueryService CreateService(ScriptedGitHubQueryService queries) =>
        new(queries, new LaunchOptions());
}
