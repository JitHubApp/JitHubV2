using JitHub.Core.Models.GitHub;
using JitHub.Core.Services.GitHub;
using JitHub.Core.Services.PullRequests;
using JitHub.Core.Tests.TestSupport;
using Xunit;

namespace JitHub.Core.Tests.Services.GitHub;

/// <summary>
/// Checks the request that each pull request, review and review comment method
/// sends: method, path, query, sign-in, API version, Accept and body.
/// </summary>
public sealed class GitHubClientServicePullRequestRequestTests
{
    private const string Token = "token";
    private const string Owner = "octo org";
    private const string Name = "c#/repo";

    private static readonly Dictionary<string, (string Response, Func<GitHubClientService, Task> Call)> Calls = new()
    {
        ["PullRequests"] = ("[]", client => client.GetPullRequestsAsync(Token, Owner, Name, 30)),
        ["PullRequestsWithEveryFilter"] = ("[]", client => client.GetPullRequestsAsync(
            Token,
            Owner,
            Name,
            30,
            2,
            new GitHubPullRequestQueryOptions
            {
                State = "closed",
                Sort = "created",
                Direction = "asc",
                Head = "octo:topic branch",
                Base = "main"
            })),
        ["PullRequestsWithBlankBranches"] = ("[]", client => client.GetPullRequestsAsync(
            Token,
            Owner,
            Name,
            30,
            queryOptions: new GitHubPullRequestQueryOptions { Head = " ", Base = "" })),
        ["PullRequest"] = ("{}", client => client.GetPullRequestAsync(Token, Owner, Name, 12)),
        ["PullRequestCommits"] = ("[]", client => client.GetPullRequestCommitsAsync(Token, Owner, Name, 12, 50, 2)),
        ["CreatePullRequest"] = ("{}", client => client.CreatePullRequestAsync(Token, Owner, Name, "Title", "octo:topic", "main", "body\r\nmore")),
        ["CreatePullRequestWithoutBody"] = ("{}", client => client.CreatePullRequestAsync(Token, Owner, Name, "Title", "topic", "main", null)),
        ["UpdatePullRequest"] = ("{}", client => client.UpdatePullRequestAsync(Token, Owner, Name, 12, "Title", "a\rb", "closed")),
        ["UpdatePullRequestWithNothing"] = ("{}", client => client.UpdatePullRequestAsync(Token, Owner, Name, 12, null, null)),
        ["AddReviewers"] = ("{}", client => client.AddPullRequestReviewersAsync(Token, Owner, Name, 12, ["mona", "hubot"])),
        ["AddNoReviewers"] = ("{}", client => client.AddPullRequestReviewersAsync(Token, Owner, Name, 12, [])),
        ["RemoveReviewers"] = ("{}", client => client.RemovePullRequestReviewersAsync(Token, Owner, Name, 12, ["mona"])),
        ["RemoveNoReviewers"] = ("{}", client => client.RemovePullRequestReviewersAsync(Token, Owner, Name, 12, [])),
        ["Merge"] = ("{}", client => client.MergePullRequestAsync(Token, Owner, Name, 12, "squash", "Title", "message\r\nmore")),
        ["MergeWithBlankTitle"] = ("{}", client => client.MergePullRequestAsync(Token, Owner, Name, 12, "merge", " ", null)),
        ["Reviews"] = ("[]", client => client.GetPullRequestReviewsAsync(Token, Owner, Name, 12, 50, 2)),
        ["ApproveWithoutBody"] = ("{}", client => client.CreatePullRequestReviewAsync(Token, Owner, Name, 12, new PullRequestReviewSubmission(PullRequestReviewDecision.Approve, null))),
        ["CommentReview"] = ("{}", client => client.CreatePullRequestReviewAsync(Token, Owner, Name, 12, new PullRequestReviewSubmission(PullRequestReviewDecision.Comment, "a\r\nb"))),
        ["RequestChanges"] = ("{}", client => client.CreatePullRequestReviewAsync(Token, Owner, Name, 12, new PullRequestReviewSubmission(PullRequestReviewDecision.RequestChanges, "fix"))),
        ["ReviewComments"] = ("[]", client => client.GetPullRequestReviewCommentsAsync(Token, Owner, Name, 12, 50, 2)),
        ["ReplyToReviewComment"] = ("{}", client => client.ReplyToPullRequestReviewCommentAsync(Token, Owner, Name, 12, 99L, "a\r\nb")),
        ["UpdateReviewComment"] = ("{}", client => client.UpdatePullRequestReviewCommentAsync(Token, Owner, Name, 99L, "c\rd")),
        ["DeleteReviewComment"] = ("{}", client => client.DeletePullRequestReviewCommentAsync(Token, Owner, Name, 99L)),
        ["ReviewCommentReactions"] = ("[]", client => client.GetPullRequestReviewCommentReactionsAsync(Token, Owner, Name, 99L, 50, 2)),
        ["ReactToReviewComment"] = ("{}", client => client.ReactToPullRequestReviewCommentAsync(Token, Owner, Name, 99L, "rocket")),
        ["DeleteReviewCommentReaction"] = ("{}", client => client.DeletePullRequestReviewCommentReactionAsync(Token, Owner, Name, 99L, 5L)),
    };

    [Theory]
    [InlineData("PullRequests", "GET /repos/octo%20org/c%23%2Frepo/pulls?state=open&sort=updated&direction=desc&per_page=30&page=1 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("PullRequestsWithEveryFilter", "GET /repos/octo%20org/c%23%2Frepo/pulls?state=closed&sort=created&direction=asc&per_page=30&page=2&head=octo%3Atopic%20branch&base=main auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("PullRequestsWithBlankBranches", "GET /repos/octo%20org/c%23%2Frepo/pulls?state=open&sort=updated&direction=desc&per_page=30&page=1 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("PullRequest", "GET /repos/octo%20org/c%23%2Frepo/pulls/12 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("PullRequestCommits", "GET /repos/octo%20org/c%23%2Frepo/pulls/12/commits?per_page=50&page=2 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("CreatePullRequest", "POST /repos/octo%20org/c%23%2Frepo/pulls auth:Bearer token version:2022-11-28 accept:application/vnd.github+json application/json {\"title\":\"Title\",\"head\":\"octo:topic\",\"base\":\"main\",\"body\":\"body\\nmore\"}")]
    [InlineData("CreatePullRequestWithoutBody", "POST /repos/octo%20org/c%23%2Frepo/pulls auth:Bearer token version:2022-11-28 accept:application/vnd.github+json application/json {\"title\":\"Title\",\"head\":\"topic\",\"base\":\"main\"}")]
    [InlineData("UpdatePullRequest", "PATCH /repos/octo%20org/c%23%2Frepo/pulls/12 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json application/json {\"title\":\"Title\",\"body\":\"a\\nb\",\"state\":\"closed\"}")]
    [InlineData("UpdatePullRequestWithNothing", "PATCH /repos/octo%20org/c%23%2Frepo/pulls/12 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json application/json {}")]
    [InlineData("AddReviewers", "POST /repos/octo%20org/c%23%2Frepo/pulls/12/requested_reviewers auth:Bearer token version:2022-11-28 accept:application/vnd.github+json application/json {\"reviewers\":[\"mona\",\"hubot\"]}")]
    [InlineData("AddNoReviewers", "")]
    [InlineData("RemoveReviewers", "DELETE /repos/octo%20org/c%23%2Frepo/pulls/12/requested_reviewers auth:Bearer token version:2022-11-28 accept:application/vnd.github+json application/json {\"reviewers\":[\"mona\"]}")]
    [InlineData("RemoveNoReviewers", "")]
    [InlineData("Merge", "PUT /repos/octo%20org/c%23%2Frepo/pulls/12/merge auth:Bearer token version:2022-11-28 accept:application/vnd.github+json application/json {\"commit_title\":\"Title\",\"commit_message\":\"message\\nmore\",\"merge_method\":\"squash\"}")]
    [InlineData("MergeWithBlankTitle", "PUT /repos/octo%20org/c%23%2Frepo/pulls/12/merge auth:Bearer token version:2022-11-28 accept:application/vnd.github+json application/json {\"merge_method\":\"merge\"}")]
    [InlineData("Reviews", "GET /repos/octo%20org/c%23%2Frepo/pulls/12/reviews?per_page=50&page=2 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("ApproveWithoutBody", "POST /repos/octo%20org/c%23%2Frepo/pulls/12/reviews auth:Bearer token version:2022-11-28 accept:application/vnd.github+json application/json {\"event\":\"APPROVE\"}")]
    [InlineData("CommentReview", "POST /repos/octo%20org/c%23%2Frepo/pulls/12/reviews auth:Bearer token version:2022-11-28 accept:application/vnd.github+json application/json {\"body\":\"a\\nb\",\"event\":\"COMMENT\"}")]
    [InlineData("RequestChanges", "POST /repos/octo%20org/c%23%2Frepo/pulls/12/reviews auth:Bearer token version:2022-11-28 accept:application/vnd.github+json application/json {\"body\":\"fix\",\"event\":\"REQUEST_CHANGES\"}")]
    [InlineData("ReviewComments", "GET /repos/octo%20org/c%23%2Frepo/pulls/12/comments?per_page=50&page=2 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("ReplyToReviewComment", "POST /repos/octo%20org/c%23%2Frepo/pulls/12/comments/99/replies auth:Bearer token version:2022-11-28 accept:application/vnd.github+json application/json {\"body\":\"a\\nb\"}")]
    [InlineData("UpdateReviewComment", "PATCH /repos/octo%20org/c%23%2Frepo/pulls/comments/99 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json application/json {\"body\":\"c\\nd\"}")]
    [InlineData("DeleteReviewComment", "DELETE /repos/octo%20org/c%23%2Frepo/pulls/comments/99 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("ReviewCommentReactions", "GET /repos/octo%20org/c%23%2Frepo/pulls/comments/99/reactions?per_page=50&page=2 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("ReactToReviewComment", "POST /repos/octo%20org/c%23%2Frepo/pulls/comments/99/reactions auth:Bearer token version:2022-11-28 accept:application/vnd.github+json application/json {\"content\":\"rocket\"}")]
    [InlineData("DeleteReviewCommentReaction", "DELETE /repos/octo%20org/c%23%2Frepo/pulls/comments/99/reactions/5 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    public async Task Request_IsTheOneGitHubExpects(string call, string expected)
    {
        (string response, Func<GitHubClientService, Task> send) = Calls[call];
        using GitHubClientHarness harness = new(response);

        await send(harness.Client);

        Assert.Equal(expected, harness.Requests);
    }

    [Theory]
    [InlineData("PullRequests", "GitHubApiException: GitHub returned an empty pull request list payload.")]
    [InlineData("PullRequestsWithEveryFilter", "GitHubApiException: GitHub returned an empty pull request list payload.")]
    [InlineData("PullRequestsWithBlankBranches", "GitHubApiException: GitHub returned an empty pull request list payload.")]
    [InlineData("PullRequest", "GitHubApiException: GitHub returned an empty pull request payload.")]
    [InlineData("PullRequestCommits", "GitHubApiException: GitHub returned an empty pull request commit list payload.")]
    [InlineData("CreatePullRequest", "GitHubApiException: GitHub returned an empty pull request payload.")]
    [InlineData("CreatePullRequestWithoutBody", "GitHubApiException: GitHub returned an empty pull request payload.")]
    [InlineData("UpdatePullRequest", "GitHubApiException: GitHub returned an empty pull request payload.")]
    [InlineData("UpdatePullRequestWithNothing", "GitHubApiException: GitHub returned an empty pull request payload.")]
    [InlineData("AddReviewers", "completed")]
    [InlineData("AddNoReviewers", "completed")]
    [InlineData("RemoveReviewers", "completed")]
    [InlineData("RemoveNoReviewers", "completed")]
    [InlineData("Merge", "GitHubApiException: GitHub returned an empty pull request merge result payload.")]
    [InlineData("MergeWithBlankTitle", "GitHubApiException: GitHub returned an empty pull request merge result payload.")]
    [InlineData("Reviews", "GitHubApiException: GitHub returned an empty pull request review list payload.")]
    [InlineData("ApproveWithoutBody", "GitHubApiException: GitHub returned an empty pull request review payload.")]
    [InlineData("CommentReview", "GitHubApiException: GitHub returned an empty pull request review payload.")]
    [InlineData("RequestChanges", "GitHubApiException: GitHub returned an empty pull request review payload.")]
    [InlineData("ReviewComments", "GitHubApiException: GitHub returned an empty pull request review comment list payload.")]
    [InlineData("ReplyToReviewComment", "GitHubApiException: GitHub returned an empty pull request review comment payload.")]
    [InlineData("UpdateReviewComment", "GitHubApiException: GitHub returned an empty pull request review comment payload.")]
    [InlineData("DeleteReviewComment", "completed")]
    [InlineData("ReviewCommentReactions", "GitHubApiException: GitHub returned an empty pull request review comment reaction list payload.")]
    [InlineData("ReactToReviewComment", "completed")]
    [InlineData("DeleteReviewCommentReaction", "completed")]
    public async Task EmptyReply_FailsOrCompletesAsBefore(string call, string expected)
    {
        (_, Func<GitHubClientService, Task> send) = Calls[call];
        using GitHubClientHarness harness = new("null");

        string outcome = await GitHubClientHarness.OutcomeAsync(() => send(harness.Client));

        Assert.Equal(expected, outcome);
    }
}
