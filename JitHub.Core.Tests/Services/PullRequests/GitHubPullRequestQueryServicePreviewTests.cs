using System;
using System.Linq;
using System.Threading.Tasks;
using JitHub.Core.Models.Activation;
using JitHub.Core.Models.GitHub;
using JitHub.Core.Models.GitHub.Commits;
using JitHub.Core.Models.GitHub.Issues;
using JitHub.Core.Models.GitHub.PullRequests;
using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.Models.GitHub.Users;
using JitHub.Core.Services.Authentication;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.Me;
using JitHub.Core.Services.PullRequests;
using JitHub.Core.Tests.TestSupport;
using Xunit;

namespace JitHub.Core.Tests.Services.PullRequests;

/// <summary>
/// Checks the data that the public access token gets. Reads send no queries
/// for it. The automation scenarios need automation folders, so a scenario set
/// here has no effect.
/// </summary>
public sealed class GitHubPullRequestQueryServicePreviewTests
{
    private const string Token = GitHubAuthenticationConstants.PublicAccessToken;

    private readonly ScriptedGitHubQueryService _queries = new(
        static _ => throw new InvalidOperationException("A preview must not send queries."));
    private readonly GitHubPullRequestQueryService _service;

    public GitHubPullRequestQueryServicePreviewTests()
    {
        _service = new GitHubPullRequestQueryService(_queries, new LaunchOptions(Scenario: "pr-shy-header"));
    }

    [Fact]
    public async Task PullRequestList_ShowsThreeOpenPullRequests()
    {
        CachedResult<GitHubPullRequest[]> page = await _service.GetPullRequestsAsync(
            Token, string.Empty, "octo", "app", new GitHubPullRequestQueryOptions { State = "closed" }, pageSize: 1, pageNumber: 4);
        PullRequestPagedSection<GitHubPullRequest> all = await _service.GetAllPullRequestsAsync(
            Token, string.Empty, "octo", "app", new GitHubPullRequestQueryOptions());

        Assert.Equal(
            [
                (12, "Keep review context visible while files load", "https://github.com/octo/app/pull/12", 0),
                (11, "Add keyboard shortcuts to pull request review", "https://github.com/octo/app/pull/11", 3),
                (10, "Resolve Markdown images in nested comments", "https://github.com/octo/app/pull/10", 2)
            ],
            page.Value!.Select(static pullRequest => (pullRequest.Number, pullRequest.Title, pullRequest.HtmlUrl, pullRequest.Comments)));
        Assert.Equal(CacheState.Fresh, page.CacheState);
        Assert.Equal(page.FetchedAt!.Value.AddMinutes(5), page.StaleAfter!.Value, TimeSpan.FromSeconds(1));
        Assert.Equal(DateTimeOffset.UtcNow, page.FetchedAt!.Value, TimeSpan.FromMinutes(1));
        Assert.Equal([12, 11, 10], all.Items.Select(static pullRequest => pullRequest.Number));
        Assert.Equal(1, all.LoadedPageCount);
        Assert.Equal(new PullRequestSectionState(CacheState.Fresh, LoadedItemCount: 3, ApiLimit: 5000), all.State);
        Assert.Empty(_queries.Queries);
    }

    [Fact]
    public async Task PullRequest_IsOpenAndReadyToMerge()
    {
        GitHubPullRequest pullRequest = (await _service.GetPullRequestAsync(Token, string.Empty, "octo", "app", 11)).Value!;

        Assert.Equal(11, pullRequest.Id);
        Assert.Equal("Add keyboard shortcuts to pull request review", pullRequest.Title);
        Assert.Equal(
            "This pull request improves the repository review experience across long conversations and large changes.",
            pullRequest.Body);
        Assert.Equal("open", pullRequest.State);
        Assert.Equal("https://github.com/octo/app/pull/11", pullRequest.HtmlUrl);
        Assert.Equal(DateTimeOffset.UtcNow.AddDays(-11), pullRequest.CreatedAt, TimeSpan.FromMinutes(1));
        Assert.Equal(DateTimeOffset.UtcNow.AddHours(-11), pullRequest.UpdatedAt, TimeSpan.FromMinutes(1));
        Assert.Equal("jithub-contributor", pullRequest.User!.Login);
        Assert.Equal(("feature/review-context", "octo:feature/review-context"), (pullRequest.Head!.GitRef, pullRequest.Head.Label));
        Assert.Equal(("main", "octo:main"), (pullRequest.Base!.GitRef, pullRequest.Base.Label));
        Assert.True(pullRequest.Mergeable);
        Assert.Equal("clean", pullRequest.MergeableState);
        Assert.Equal(["reviewer"], pullRequest.RequestedReviewers!.Select(static reviewer => reviewer.Login));
        Assert.Equal(
            "Resolve Markdown images in nested comments",
            (await _service.GetPullRequestAsync(Token, string.Empty, "octo", "app", 3)).Value!.Title);
        Assert.Empty(_queries.Queries);
    }

    [Fact]
    public async Task Issue_MirrorsThePullRequest()
    {
        GitHubIssue issue = (await _service.GetPullRequestIssueAsync(Token, string.Empty, "octo", "app", 12)).Value!;

        Assert.Equal((12L, 12), (issue.Id, issue.Number));
        Assert.Equal("Keep review context visible while files load", issue.Title);
        Assert.Equal("Preview mirrored issue metadata for this pull request.", issue.Body);
        Assert.Equal("open", issue.State);
        Assert.Equal("https://github.com/octo/app/pull/12", issue.HtmlUrl);
        Assert.Equal(2, issue.Comments);
        Assert.Equal(DateTimeOffset.UtcNow.AddDays(-3), issue.CreatedAt, TimeSpan.FromMinutes(1));
        Assert.Equal("jithub-contributor", issue.User!.Login);
        Assert.Equal(["jithub-contributor"], issue.Assignees!.Select(static assignee => assignee.Login));
        Assert.Equal([("ui", "7bc7a6")], issue.Labels!.Select(static label => (label.Name, label.Color)));
        Assert.NotNull(issue.Reactions);
        Assert.Empty(_queries.Queries);
    }

    [Fact]
    public async Task Comments_HaveOneCommentWithReactions()
    {
        GitHubIssueComment[] comments = (await _service.GetPullRequestCommentsAsync(Token, string.Empty, "octo", "app", 7, 1)).Value!;
        PullRequestPagedSection<GitHubIssueComment> all =
            await _service.GetAllPullRequestCommentsAsync(Token, string.Empty, "octo", "app", 7);

        GitHubIssueComment comment = Assert.Single(comments);
        Assert.Equal(700, comment.Id);
        Assert.Equal("IC_preview_7_0", comment.NodeId);
        Assert.Equal("https://github.com/JitHubApp/JitHubV2/pull/7#issuecomment-700", comment.HtmlUrl);
        Assert.StartsWith("I tested this with a long conversation", comment.Body, StringComparison.Ordinal);
        Assert.Equal("reviewer", comment.User!.Login);
        Assert.Equal((6, 4, 2), (comment.Reactions!.TotalCount, comment.Reactions.PlusOne, comment.Reactions.Eyes));
        Assert.Equal(DateTimeOffset.UtcNow.AddHours(-3), comment.CreatedAt, TimeSpan.FromMinutes(1));
        Assert.Equal([700L], all.Items.Select(static item => item.Id));
        Assert.Equal(new PullRequestSectionState(CacheState.Fresh, LoadedItemCount: 1), all.State);
        Assert.Empty(_queries.Queries);
    }

    [Fact]
    public async Task CommitsFilesReviewsAndTimeline_HaveOneItemEach()
    {
        GitHubCommit commit = Assert.Single((await _service.GetPullRequestCommitsAsync(Token, "", "octo", "app", 7, 1)).Value!);
        GitHubCommitFile file = Assert.Single((await _service.GetPullRequestFilesAsync(Token, "", "octo", "app", 7, 1)).Value!);
        GitHubPullRequestReview review = Assert.Single((await _service.GetPullRequestReviewsAsync(Token, "", "octo", "app", 7, 1)).Value!);
        GitHubIssueEvent timelineEvent = Assert.Single((await _service.GetPullRequestTimelineEventsAsync(Token, "", "octo", "app", 7, 1)).Value!);

        Assert.Equal("3f9a1c2", commit.Sha);
        Assert.Equal("Polish pull request workspace", commit.Commit!.Message);
        Assert.Equal("preview-author", commit.Commit.Author!.Name);
        Assert.Equal("JitHub.WinUI/Views/Pages/RepoPullRequestPage.xaml", file.Filename);
        Assert.Equal(("modified", 3, 1, 4), (file.Status, file.Additions, file.Deletions, file.Changes));
        Assert.Equal(
            "@@ -10,3 +10,5 @@\n <Grid>\n-  <TextBlock />\n+  <commit:CommitDiffViewer />\n+  <Button Content=\"Submit review\" />\n </Grid>",
            file.Patch);
        Assert.Equal((1L, "APPROVED", "reviewer"), (review.Id, review.State, review.User!.Login));
        Assert.Equal("Looks good after the responsive pass.", review.Body);
        Assert.Equal((1L, "review_requested"), (timelineEvent.Id, timelineEvent.Event));
        Assert.Equal(("preview-author", "reviewer"), (timelineEvent.Actor!.Login, timelineEvent.RequestedReviewer!.Login));
        Assert.Empty(_queries.Queries);
    }

    [Fact]
    public async Task ReviewComments_HaveACommentAndItsReply()
    {
        GitHubPullRequestReviewComment[] comments =
            (await _service.GetPullRequestReviewCommentsAsync(Token, "", "octo", "app", 7, 1)).Value!;

        Assert.Equal([200L, 201L], comments.Select(static comment => comment.Id));
        Assert.Equal(["PRRC_preview_200", "PRRC_preview_201"], comments.Select(static comment => comment.NodeId));
        Assert.Equal(new long?[] { null, 200L }, comments.Select(static comment => comment.InReplyToId));
        Assert.All(comments, static comment => Assert.Equal(1, comment.PullRequestReviewId));
        Assert.Equal("@@ -1,3 +1,3 @@\n+ AdaptiveWorkspace", comments[0].DiffHunk);
        Assert.Equal((4, 3, 1), (comments[0].Reactions!.TotalCount, comments[0].Reactions!.PlusOne, comments[0].Reactions!.Heart));
        Assert.Equal((1, 1), (comments[1].Reactions!.TotalCount, comments[1].Reactions!.Hooray));
        Assert.Equal(["reviewer", "jithub-preview"], comments.Select(static comment => comment.User!.Login));
        Assert.Equal(
            "https://github.com/JitHubApp/JitHubV2/pull/1#discussion_r201",
            comments[1].HtmlUrl);
        Assert.Empty(_queries.Queries);
    }

    [Fact]
    public async Task RepositoryMetadataAndReactions_AreSmallCompleteLists()
    {
        PullRequestPagedSection<GitHubBranch> branches = await _service.GetAllRepositoryBranchesAsync(Token, "", "octo", "app");
        PullRequestPagedSection<GitHubActor> collaborators = await _service.GetAllRepositoryCollaboratorsAsync(Token, "", "octo", "app");
        PullRequestPagedSection<GitHubActor> assignees = await _service.GetAllRepositoryAssigneesAsync(Token, "", "octo", "app");
        PullRequestPagedSection<GitHubLabel> labels = await _service.GetAllRepositoryLabelsAsync(Token, "", "octo", "app");
        PullRequestPagedSection<GitHubMilestone> milestones = await _service.GetAllRepositoryMilestonesAsync(Token, "", "octo", "app");
        PullRequestPagedSection<GitHubReaction>[] reactions =
        [
            await _service.GetAllPullRequestReactionsAsync(Token, "", "octo", "app", 7),
            await _service.GetAllPullRequestCommentReactionsAsync(Token, "", "octo", "app", 700),
            await _service.GetAllPullRequestReviewCommentReactionsAsync(Token, "", "octo", "app", 200)
        ];

        Assert.Equal(["main", "feature/native-pr"], branches.Items.Select(static branch => branch.Name));
        Assert.Equal([(1L, "preview-author")], collaborators.Items.Select(static actor => (actor.Id, actor.Login)));
        Assert.Equal([(1L, "preview-author")], assignees.Items.Select(static actor => (actor.Id, actor.Login)));
        Assert.Equal([(1L, "ui", "7bc7a6")], labels.Items.Select(static label => (label.Id, label.Name, label.Color)));
        Assert.Equal([(1, "vNext", "open")], milestones.Items.Select(static milestone => (milestone.Number, milestone.Title, milestone.State)));
        Assert.Equal(new PullRequestSectionState(CacheState.Fresh, LoadedItemCount: 2), branches.State);
        Assert.Equal((1, PagedDataCompleteness.Complete, (int?)null), (branches.LoadedPageCount, branches.Completeness, branches.ApiLimit));
        Assert.Equal(new PullRequestSectionState(CacheState.Fresh, LoadedItemCount: 1), milestones.State);
        Assert.All(reactions, static section =>
        {
            Assert.Empty(section.Items);
            Assert.Equal(new PullRequestSectionState(CacheState.Fresh), section.State);
            Assert.Equal(1, section.LoadedPageCount);
        });
        Assert.Empty(_queries.Queries);
    }

    [Fact]
    public async Task Aggregates_UseThePreviewData()
    {
        PullRequestDetailAggregate detail = (await _service.GetPullRequestDetailAsync(Token, "", "octo", "app", 11))!;
        PullRequestConversationAggregate prefetch = (await _service.GetPullRequestPrefetchAsync(Token, "", "octo", "app", 11))!;
        PullRequestCapabilitySnapshot capabilities = (await _service.RefreshPullRequestCapabilitiesAsync(Token, "", "octo", "app", 11))!;

        Assert.Equal(11, detail.PullRequest.Number);
        Assert.Equal(11, detail.Issue!.Number);
        Assert.Equal(
            [1, 1, 1, 2, 1, 1],
            new[]
            {
                detail.Comments.Length,
                detail.Commits.Length,
                detail.Reviews.Length,
                detail.ReviewComments.Length,
                detail.TimelineEvents.Length,
                detail.ChangedFiles.Length
            });
        Assert.Equal(new PullRequestSectionState(CacheState.Fresh), detail.PullRequestState);
        Assert.Equal(new PullRequestSectionState(CacheState.Fresh, LoadedItemCount: 1, ApiLimit: 250), detail.CommitsState);
        Assert.Equal(11, prefetch.PullRequest.Number);
        Assert.Equal([1100L], prefetch.Comments.Select(static comment => comment.Id));
        Assert.Equal(new PullRequestSectionState(CacheState.Fresh, LoadedItemCount: 1), prefetch.CommentsState);
        Assert.Equal("app", capabilities.Repository.Name);
        Assert.Equal("octo/app", capabilities.Repository.FullName);
        Assert.Equal("octo", capabilities.Repository.Owner!.Login);
        Assert.True(capabilities.Repository.Permissions!.Pull);
        Assert.False(capabilities.Repository.Permissions.Push);
        Assert.Equal(11, capabilities.PullRequest.Number);
        Assert.Equal(11, capabilities.Issue!.Number);
        Assert.Empty(_queries.Queries);
    }

    [Fact]
    public async Task RefreshingEverySection_StillReadsThePublicAccount()
    {
        ScriptedGitHubQueryService queries = new(PullRequestQueryScript.Empty);
        GitHubPullRequestQueryService service = new(queries, new LaunchOptions());

        await service.RefreshAllPullRequestCommentsAsync(Token, "", "octo", "app", 7);
        await service.RefreshAllPullRequestCommitsAsync(Token, "", "octo", "app", 7);
        await service.RefreshAllPullRequestReviewsAsync(Token, "", "octo", "app", 7);
        await service.RefreshAllPullRequestReviewCommentsAsync(Token, "", "octo", "app", 7);
        await service.RefreshAllPullRequestTimelineEventsAsync(Token, "", "octo", "app", 7);

        Assert.Equal(5, queries.Queries.Count);
        Assert.All(queries.Queries, static query =>
        {
            Assert.True(query.IsRefresh);
            Assert.Equal("public", query.UserId);
            Assert.Equal(Token, query.AccessToken);
        });
    }
}
