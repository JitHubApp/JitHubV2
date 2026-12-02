using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using JitHub.Core.Models.Activation;
using JitHub.Core.Models.GitHub;
using JitHub.Core.Models.GitHub.Commits;
using JitHub.Core.Models.GitHub.Issues;
using JitHub.Core.Models.GitHub.PullRequests;
using JitHub.Core.Services.Authentication;
using JitHub.Core.Services.Me;
using JitHub.Core.Services.Performance;
using JitHub.Core.Services.PullRequests;
using JitHub.Core.Tests.Services.Performance;
using JitHub.Core.Tests.TestSupport;
using Xunit;

namespace JitHub.Core.Tests.Services.PullRequests;

/// <summary>
/// Checks the preview data that the performance gate and the automation
/// probes use: the large pull request list, more comments while performance
/// is measured, and the pr-shy-header and pr-reply-identities scenarios. They
/// are turned on with environment variables that affect the whole process, so
/// these tests can't run alongside others.
/// </summary>
[Collection(ProductPerformanceReadinessCollection.Name)]
public sealed class GitHubPullRequestQueryServicePerformanceFixtureTests : IDisposable
{
    private const string Token = GitHubAuthenticationConstants.PublicAccessToken;

    private static readonly string[] VariableNames =
    [
        "JITHUB_PERFORMANCE_FIXTURE",
        "JITHUB_AUTOMATION_DATA_ROOT",
        "JITHUB_PREVIEW_PAGE",
        "JITHUB_PREVIEW_SCENARIO"
    ];

    private readonly (string Name, string? Value)[] _previousVariables =
        VariableNames.Select(static name => (name, Environment.GetEnvironmentVariable(name))).ToArray();
    private readonly string _dataRoot =
        Path.Combine(Path.GetTempPath(), "JitHub.Core.Tests", Guid.NewGuid().ToString("N"));
    private readonly ScriptedGitHubQueryService _queries = new(
        static _ => throw new InvalidOperationException("A preview must not send queries."));

    public GitHubPullRequestQueryServicePerformanceFixtureTests()
    {
        foreach (string name in VariableNames)
        {
            Environment.SetEnvironmentVariable(name, null);
        }
    }

    public void Dispose()
    {
        foreach ((string name, string? value) in _previousVariables)
        {
            Environment.SetEnvironmentVariable(name, value);
        }

        if (Directory.Exists(_dataRoot))
        {
            Directory.Delete(_dataRoot, recursive: true);
        }

        Assert.Empty(_queries.Queries);
    }

    [Theory]
    [InlineData(null, ProductPerformanceLargeAccountFixture.StandardRouteItemCount)]
    [InlineData(ProductPerformanceLargeAccountFixture.Scenario, ProductPerformanceLargeAccountFixture.WorkItemCount)]
    public async Task PullRequestList_UsesTheFixture(string? scenario, int expectedCount)
    {
        Environment.SetEnvironmentVariable("JITHUB_PERFORMANCE_FIXTURE", "1");
        UseAutomationFolders("repo-pull-requests");
        Environment.SetEnvironmentVariable("JITHUB_PREVIEW_SCENARIO", scenario);

        GitHubPullRequest[] page = (await CreateService().GetPullRequestsAsync(
            Token, string.Empty, "octo", "app", new GitHubPullRequestQueryOptions(), pageSize: 10, pageNumber: 3)).Value!;
        PullRequestPagedSection<GitHubPullRequest> all = await CreateService().GetAllPullRequestsAsync(
            Token, string.Empty, "octo", "app", new GitHubPullRequestQueryOptions());

        Assert.Equal(expectedCount, page.Length);
        Assert.Equal("Performance pull request 0001", page[0].Title);
        Assert.Equal("https://github.com/octo/app/pull/1", page[0].HtmlUrl);
        // The fixture returns every pull request for each page, so the
        // second page adds nothing and the list ends as partial.
        Assert.Equal(expectedCount, all.Items.Length);
        Assert.Equal(2, all.LoadedPageCount);
        Assert.Equal(PagedDataCompleteness.Partial, all.Completeness);
    }

    [Fact]
    public async Task PullRequestList_NeedsAutomationFoldersForTheFixture()
    {
        Environment.SetEnvironmentVariable("JITHUB_PERFORMANCE_FIXTURE", "1");

        GitHubPullRequest[] page = (await CreateService().GetPullRequestsAsync(
            Token, string.Empty, "octo", "app", new GitHubPullRequestQueryOptions(), pageSize: 10)).Value!;

        Assert.Equal([12, 11, 10], page.Select(static pullRequest => pullRequest.Number));
    }

    [Fact]
    public async Task Comments_AreEightWhilePerformanceIsMeasured()
    {
        Environment.SetEnvironmentVariable("JITHUB_PERFORMANCE_FIXTURE", "1");

        GitHubIssueComment[] comments =
            (await CreateService().GetPullRequestCommentsAsync(Token, string.Empty, "octo", "app", 5, 1)).Value!;

        Assert.Equal(Enumerable.Range(500, 8).Select(static id => (long)id), comments.Select(static comment => comment.Id));
        Assert.Equal(
            ["reviewer", "maintainer", "reviewer", "maintainer", "reviewer", "maintainer", "reviewer", "maintainer"],
            comments.Select(static comment => comment.User!.Login));
        Assert.Equal("The latest build also preserves the selected file when the conversation refreshes.", comments[1].Body);
        Assert.Equal("Keyboard navigation now reaches the review actions in the same order as the page.", comments[2].Body);
        Assert.All(comments[3..], static comment => Assert.Equal("The updated review is ready for another pass.", comment.Body));
        Assert.Equal(6, comments[0].Reactions!.TotalCount);
        Assert.All(comments[1..], static comment => Assert.Equal(0, comment.Reactions!.TotalCount));
        Assert.Equal(DateTimeOffset.UtcNow.AddHours(-10), comments[7].CreatedAt, TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task ShyHeaderScenario_FillsEverySectionPastTheHeader()
    {
        Environment.SetEnvironmentVariable("JITHUB_PERFORMANCE_FIXTURE", "1");
        UseAutomationFolders("repo-pull-requests");
        GitHubPullRequestQueryService service = CreateService("PR-Shy-Header");

        GitHubIssueComment[] comments = (await service.GetPullRequestCommentsAsync(Token, "", "octo", "app", 5, 1)).Value!;
        GitHubCommit[] commits = (await service.GetPullRequestCommitsAsync(Token, "", "octo", "app", 5, 1)).Value!;
        GitHubCommitFile file = Assert.Single((await service.GetPullRequestFilesAsync(Token, "", "octo", "app", 5, 1)).Value!);
        GitHubPullRequestReview[] reviews = (await service.GetPullRequestReviewsAsync(Token, "", "octo", "app", 5, 1)).Value!;
        GitHubIssueEvent[] events = (await service.GetPullRequestTimelineEventsAsync(Token, "", "octo", "app", 5, 1)).Value!;
        GitHubPullRequestReviewComment[] reviewComments =
            (await service.GetPullRequestReviewCommentsAsync(Token, "", "octo", "app", 5, 1)).Value!;

        Assert.Equal(12, comments.Length);
        Assert.Equal(24, commits.Length);
        Assert.Equal(("3f9a001", "Polish pull request workspace stage 01", "reviewer"), Describe(commits[0]));
        Assert.Equal(("3f9a024", "Polish pull request workspace stage 24", "preview-author"), Describe(commits[^1]));
        Assert.Equal(DateTimeOffset.UtcNow.AddMinutes(-24 * 12), commits[^1].Commit!.Author!.Date!.Value, TimeSpan.FromMinutes(1));
        Assert.Equal(("modified", 160, 1, 161), (file.Status, file.Additions, file.Deletions, file.Changes));
        string[] patch = file.Patch!.Split('\n');
        Assert.Equal(164, patch.Length);
        Assert.Equal(["@@ -10,3 +10,163 @@", " <Grid>", "-  <TextBlock />"], patch[..3]);
        Assert.Equal("+  <TextBlock Text=\"Preview diff row 001\" />", patch[3]);
        Assert.Equal("+  <TextBlock Text=\"Preview diff row 160\" />", patch[162]);
        Assert.Equal(" </Grid>", patch[163]);
        Assert.Equal(18, reviews.Length);
        Assert.Equal((1L, "APPROVED", "maintainer"), (reviews[0].Id, reviews[0].State, reviews[0].User!.Login));
        Assert.Equal((3L, "CHANGES_REQUESTED", "maintainer"), (reviews[2].Id, reviews[2].State, reviews[2].User!.Login));
        Assert.Equal("Responsive review checkpoint 18 remains readable while the section scrolls.", reviews[^1].Body);
        Assert.Equal(24, events.Length);
        Assert.Equal(("maintainer", "reviewer-01"), (events[0].Actor!.Login, events[0].RequestedReviewer!.Login));
        Assert.Equal(("preview-author", "reviewer-24"), (events[^1].Actor!.Login, events[^1].RequestedReviewer!.Login));
        Assert.Equal([200L, 201L], reviewComments.Select(static comment => comment.Id));
    }

    [Fact]
    public async Task ReplyIdentityScenario_AddsReviewsAndCommentsWithoutIds()
    {
        UseAutomationFolders("repo-pull-requests");
        GitHubPullRequestQueryService service = CreateService("pr-reply-identities");

        GitHubPullRequestReview[] reviews = (await service.GetPullRequestReviewsAsync(Token, "", "octo", "app", 5, 1)).Value!;
        GitHubPullRequestReviewComment[] comments =
            (await service.GetPullRequestReviewCommentsAsync(Token, "", "octo", "app", 5, 1)).Value!;
        PullRequestPagedSection<GitHubPullRequestReview> allReviews =
            await service.GetAllPullRequestReviewsAsync(Token, "", "octo", "app", 5);
        PullRequestPagedSection<GitHubPullRequestReviewComment> allComments =
            await service.GetAllPullRequestReviewCommentsAsync(Token, "", "octo", "app", 5);

        Assert.Equal([0L, 0L, 1L], reviews.Select(static review => review.Id));
        Assert.Equal(["COMMENTED", "PENDING", "APPROVED"], reviews.Select(static review => review.State));
        Assert.All(reviews[..2], static review =>
        {
            Assert.Null(review.User);
            Assert.Null(review.NodeId);
            Assert.Null(review.SubmittedAt);
            Assert.Equal(string.Empty, review.Body);
        });
        Assert.Equal([0L, 0L, 200L, 201L], comments.Select(static comment => comment.Id));
        Assert.Equal(
            [("fixture/a.cs", "Identityless review fixture A."), ("fixture/b.cs", "Identityless review fixture B.")],
            comments[..2].Select(static comment => (comment.Path, comment.Body)));
        Assert.All(comments[..2], static comment =>
        {
            Assert.Null(comment.User);
            Assert.Null(comment.NodeId);
            Assert.Null(comment.PullRequestReviewId);
            Assert.Equal(default(DateTimeOffset), comment.CreatedAt);
        });
        Assert.Equal(3, allReviews.Items.Length);
        Assert.Equal(4, allComments.Items.Length);
    }

    [Theory]
    [InlineData(false, "pr-shy-header")]
    [InlineData(false, "pr-reply-identities")]
    [InlineData(true, "pr-other")]
    public async Task Scenarios_NeedAutomationFoldersAndAKnownName(bool useAutomationFolders, string scenario)
    {
        if (useAutomationFolders)
        {
            UseAutomationFolders("repo-pull-requests");
        }

        GitHubPullRequestQueryService service = CreateService(scenario);

        Assert.Single((await service.GetPullRequestCommentsAsync(Token, "", "octo", "app", 5, 1)).Value!);
        Assert.Single((await service.GetPullRequestCommitsAsync(Token, "", "octo", "app", 5, 1)).Value!);
        Assert.Single((await service.GetPullRequestReviewsAsync(Token, "", "octo", "app", 5, 1)).Value!);
        Assert.Equal(2, (await service.GetPullRequestReviewCommentsAsync(Token, "", "octo", "app", 5, 1)).Value!.Length);
        Assert.Single((await service.GetPullRequestTimelineEventsAsync(Token, "", "octo", "app", 5, 1)).Value!);
        Assert.Equal(3, Assert.Single((await service.GetPullRequestFilesAsync(Token, "", "octo", "app", 5, 1)).Value!).Additions);
    }

    private void UseAutomationFolders(string page)
    {
        Environment.SetEnvironmentVariable("JITHUB_AUTOMATION_DATA_ROOT", _dataRoot);
        Environment.SetEnvironmentVariable("JITHUB_PREVIEW_PAGE", page);
    }

    private GitHubPullRequestQueryService CreateService(string? scenario = null) =>
        new(_queries, new LaunchOptions(Scenario: scenario));

    private static (string Sha, string? Message, string? Author) Describe(GitHubCommit commit) =>
        (commit.Sha, commit.Commit!.Message, commit.Commit.Author!.Name);
}
