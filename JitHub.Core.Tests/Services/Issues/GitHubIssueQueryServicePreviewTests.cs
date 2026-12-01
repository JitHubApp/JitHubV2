using System;
using System.Linq;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub;
using JitHub.Core.Models.GitHub.Issues;
using JitHub.Core.Services.Authentication;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.Issues;
using JitHub.Core.Services.Me;
using JitHub.Core.Tests.TestSupport;
using Xunit;

namespace JitHub.Core.Tests.Services.Issues;

/// <summary>Checks the data that the public access token gets. No queries are sent for it.</summary>
public sealed class GitHubIssueQueryServicePreviewTests : IDisposable
{
    private const string Token = GitHubAuthenticationConstants.PublicAccessToken;

    private readonly ScriptedGitHubQueryService _queries = new(
        static _ => throw new InvalidOperationException("A preview must not send queries."));
    private readonly GitHubIssueQueryService _service;

    public GitHubIssueQueryServicePreviewTests()
    {
        _service = new GitHubIssueQueryService(_queries);
    }

    public void Dispose() => Assert.Empty(_queries.Queries);

    [Fact]
    public async Task IssueList_ShowsThreeIssuesFromTheOpenRepository()
    {
        GitHubIssueQueryOptions options = new();

        IssuePagedSection<GitHubIssue> all = await _service.GetAllIssuesAsync(
            Token, string.Empty, "octo", "app", options);
        CachedResult<GitHubIssue[]> first = await _service.GetIssuesPageAsync(
            Token, string.Empty, "octo", "app", options, pageSize: 1);
        CachedResult<GitHubIssue[]> second = await _service.GetIssuesPageAsync(
            Token, string.Empty, "octo", "app", options, pageSize: 1, pageNumber: 2);

        Assert.Equal(
            [
                (3, "Improve cached issue navigation", "https://github.com/octo/app/issues/3"),
                (2, "Polish responsive issue inspector", "https://github.com/octo/app/issues/2"),
                (1, "Keep issue refreshes quiet", "https://github.com/octo/app/issues/1")
            ],
            all.Items.Select(static issue => (issue.Number, issue.Title, issue.HtmlUrl)));
        Assert.All(
            all.Items,
            static issue => Assert.Equal("https://api.github.com/repos/octo/app", issue.RepositoryUrl));
        Assert.Equal(PagedDataCompleteness.Complete, all.State.Completeness);
        Assert.Equal(CacheState.Fresh, all.State.CacheState);
        Assert.Equal(1, all.State.LoadedPageCount);
        Assert.Equal(CacheState.Fresh, first.CacheState);
        Assert.Equal(first.FetchedAt!.Value.AddMinutes(5), first.StaleAfter!.Value, TimeSpan.FromSeconds(5));
        Assert.Equal(3, first.Value!.Length);
        Assert.Empty(second.Value!);
    }

    [Fact]
    public async Task Detail_AlwaysShowsTheSameIssueWithOneComment()
    {
        IssueDetailAggregate? detail = await _service.GetIssueDetailAsync(Token, string.Empty, "octo", "app", 1);
        CachedResult<GitHubIssue> refreshed = await _service.RefreshIssueAsync(Token, string.Empty, "octo", "app", 1);
        IssuePrefetchAggregate prefetch = await _service.GetIssuePrefetchAsync(Token, string.Empty, "octo", "app", 1);

        Assert.NotNull(detail);
        Assert.Equal("https://github.com/JitHubApp/JitHubV2/issues/3", detail.Issue.HtmlUrl);
        Assert.Equal(detail.Issue.HtmlUrl, refreshed.Value!.HtmlUrl);
        Assert.Equal(detail.Issue.HtmlUrl, prefetch.Issue!.HtmlUrl);
        Assert.Empty(detail.TimelineEvents);
        GitHubIssueComment comment = Assert.Single(detail.Comments);
        Assert.Equal(301, comment.Id);
        Assert.Equal("jithub-reviewer", comment.User!.Login);
        Assert.Equal(comment.Id, Assert.Single(prefetch.Comments).Id);
    }

    [Fact]
    public async Task Comment_HasReactionCounts()
    {
        IssuePagedSection<GitHubIssueComment> comments = await _service.GetAllIssueCommentsAsync(
            Token, string.Empty, "octo", "app", 3);

        GitHubReactionSummary reactions = Assert.Single(comments.Items).Reactions!;
        Assert.Equal(3, reactions.PlusOne);
        Assert.Equal(2, reactions.Heart);
        Assert.Equal(reactions.PlusOne + reactions.Heart, reactions.TotalCount);
    }

    [Fact]
    public async Task EventsReactionsAndMetadata_AreEmpty()
    {
        CachedResult<GitHubIssueEvent[]> events = await _service.GetIssueEventsPageAsync(
            Token, string.Empty, "octo", "app", 3, pageSize: 30);
        CachedResult<GitHubReaction[]> issueReactions = await _service.GetIssueReactionsAsync(
            Token, string.Empty, "octo", "app", 3);
        CachedResult<GitHubReaction[]> commentReactions = await _service.GetIssueCommentReactionsAsync(
            Token, string.Empty, "octo", "app", 301);
        IssueRepositoryMetadata metadata = await _service.GetRepositoryMetadataAsync(
            Token, string.Empty, "octo", "app");

        Assert.Empty(events.Value!);
        Assert.Empty(issueReactions.Value!);
        Assert.Empty(commentReactions.Value!);
        Assert.Empty(metadata.Assignees);
        Assert.Empty(metadata.Labels);
        Assert.Empty(metadata.Milestones);
        Assert.All(
            new[] { metadata.AssigneesState, metadata.LabelsState, metadata.MilestonesState },
            static state => Assert.Equal(PagedDataCompleteness.Complete, state.Completeness));
    }
}
