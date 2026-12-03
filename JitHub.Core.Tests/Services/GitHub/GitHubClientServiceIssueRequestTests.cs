using JitHub.Core.Models.GitHub;
using JitHub.Core.Services.GitHub;
using JitHub.Core.Tests.TestSupport;
using Xunit;

namespace JitHub.Core.Tests.Services.GitHub;

/// <summary>
/// Checks the request that each issue, comment and reaction method sends:
/// method, path, query, sign-in, API version, Accept and body.
/// </summary>
public sealed class GitHubClientServiceIssueRequestTests
{
    private const string Token = "token";
    private const string Owner = "octo org";
    private const string Name = "c#/repo";

    private static readonly Dictionary<string, (string Response, Func<GitHubClientService, Task> Call)> Calls = new()
    {
        ["Issues"] = ("[]", client => client.GetIssuesAsync(Token, Owner, Name, 30)),
        ["IssuesWithEveryFilter"] = ("[]", client => client.GetIssuesAsync(Token, Owner, Name, 30, 2, AllIssueFilters())),
        ["IssuesWithBlankFilters"] = ("[]", client => client.GetIssuesAsync(Token, Owner, Name, 30, 2, BlankIssueFilters(), includePullRequests: true)),
        ["CurrentUserIssues"] = ("[]", client => client.GetCurrentUserIssuesAsync(Token, 30)),
        ["CurrentUserIssuesWithEveryFilter"] = ("[]", client => client.GetCurrentUserIssuesAsync(Token, 30, 2, AllIssueFilters())),
        ["Issue"] = ("{}", client => client.GetIssueAsync(Token, Owner, Name, 7)),
        ["IssueEvents"] = ("[]", client => client.GetIssueEventsAsync(Token, Owner, Name, 7, 50, 2)),
        ["CreateIssue"] = ("{}", client => client.CreateIssueAsync(Token, Owner, Name, "Title", "one\r\ntwo\rthree\nfour")),
        ["CreateIssueWithoutBody"] = ("{}", client => client.CreateIssueAsync(Token, Owner, Name, "Title", null)),
        ["UpdateIssue"] = ("{}", client => client.UpdateIssueAsync(Token, Owner, Name, 7, "New title", "a\r\nb", "closed")),
        ["UpdateIssueWithNothing"] = ("{}", client => client.UpdateIssueAsync(Token, Owner, Name, 7, null, null)),
        ["UpdateIssueMetadata"] = ("{}", client => client.UpdateIssueMetadataAsync(Token, Owner, Name, 7, ["mona", "hubot"], ["bug"], 3)),
        ["ClearIssueMetadata"] = ("{}", client => client.UpdateIssueMetadataAsync(Token, Owner, Name, 7, [], [], null)),
        ["IssueComments"] = ("[]", client => client.GetIssueCommentsAsync(Token, Owner, Name, 7, 50, 2)),
        ["CreateIssueComment"] = ("{}", client => client.CreateIssueCommentAsync(Token, Owner, Name, 7, "hi\r\nthere")),
        ["UpdateIssueComment"] = ("{}", client => client.UpdateIssueCommentAsync(Token, Owner, Name, 99L, "x\ry")),
        ["DeleteIssueComment"] = ("{}", client => client.DeleteIssueCommentAsync(Token, Owner, Name, 99L)),
        ["PinIssueComment"] = ("{}", client => client.PinIssueCommentAsync(Token, Owner, Name, 99L)),
        ["UnpinIssueComment"] = ("{}", client => client.UnpinIssueCommentAsync(Token, Owner, Name, 99L)),
        ["MinimizeComment"] = ("{\"data\":{}}", client => client.MinimizeCommentAsync(Token, "IC_node", "OUTDATED")),
        ["UnminimizeComment"] = ("{\"data\":{}}", client => client.UnminimizeCommentAsync(Token, "IC_node")),
        ["IssueReactions"] = ("[]", client => client.GetIssueReactionsAsync(Token, Owner, Name, 7, 50, 2)),
        ["IssueCommentReactions"] = ("[]", client => client.GetIssueCommentReactionsAsync(Token, Owner, Name, 99L, 50, 2)),
        ["ReactToIssue"] = ("{}", client => client.ReactToIssueAsync(Token, Owner, Name, 7, "+1")),
        ["ReactToIssueComment"] = ("{}", client => client.ReactToIssueCommentAsync(Token, Owner, Name, 99L, "heart")),
        ["DeleteIssueReaction"] = ("{}", client => client.DeleteIssueReactionAsync(Token, Owner, Name, 7, 5L)),
        ["DeleteIssueCommentReaction"] = ("{}", client => client.DeleteIssueCommentReactionAsync(Token, Owner, Name, 99L, 5L)),
    };

    [Theory]
    [InlineData("Issues", "GET /repos/octo%20org/c%23%2Frepo/issues?state=open&sort=updated&direction=desc&per_page=30&page=1 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("IssuesWithEveryFilter", "GET /repos/octo%20org/c%23%2Frepo/issues?state=all&sort=created&direction=asc&per_page=30&page=2&since=2026-01-02T01%3A04%3A05.0000000Z&labels=bug%2Chelp%20wanted&milestone=3&assignee=mona&creator=hubot&mentioned=octo%20cat&filter=all auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("IssuesWithBlankFilters", "GET /repos/octo%20org/c%23%2Frepo/issues?state=open&sort=updated&direction=desc&per_page=30&page=2 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("CurrentUserIssues", "GET /issues?state=open&sort=updated&direction=desc&per_page=30&page=1 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("CurrentUserIssuesWithEveryFilter", "GET /issues?state=all&sort=created&direction=asc&per_page=30&page=2&since=2026-01-02T01%3A04%3A05.0000000Z&labels=bug%2Chelp%20wanted&filter=all auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("Issue", "GET /repos/octo%20org/c%23%2Frepo/issues/7 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("IssueEvents", "GET /repos/octo%20org/c%23%2Frepo/issues/7/events?per_page=50&page=2 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("CreateIssue", "POST /repos/octo%20org/c%23%2Frepo/issues auth:Bearer token version:2022-11-28 accept:application/vnd.github+json application/json {\"title\":\"Title\",\"body\":\"one\\ntwo\\nthree\\nfour\"}")]
    [InlineData("CreateIssueWithoutBody", "POST /repos/octo%20org/c%23%2Frepo/issues auth:Bearer token version:2022-11-28 accept:application/vnd.github+json application/json {\"title\":\"Title\"}")]
    [InlineData("UpdateIssue", "PATCH /repos/octo%20org/c%23%2Frepo/issues/7 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json application/json {\"title\":\"New title\",\"body\":\"a\\nb\",\"state\":\"closed\"}")]
    [InlineData("UpdateIssueWithNothing", "PATCH /repos/octo%20org/c%23%2Frepo/issues/7 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json application/json {}")]
    [InlineData("UpdateIssueMetadata", "PATCH /repos/octo%20org/c%23%2Frepo/issues/7 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json application/json {\"assignees\":[\"mona\",\"hubot\"],\"labels\":[\"bug\"],\"milestone\":3}")]
    [InlineData("ClearIssueMetadata", "PATCH /repos/octo%20org/c%23%2Frepo/issues/7 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json application/json {\"assignees\":[],\"labels\":[],\"milestone\":null}")]
    [InlineData("IssueComments", "GET /repos/octo%20org/c%23%2Frepo/issues/7/comments?sort=created&direction=asc&per_page=50&page=2 auth:Bearer token version:2026-03-10 accept:application/vnd.github+json")]
    [InlineData("CreateIssueComment", "POST /repos/octo%20org/c%23%2Frepo/issues/7/comments auth:Bearer token version:2022-11-28 accept:application/vnd.github+json application/json {\"body\":\"hi\\nthere\"}")]
    [InlineData("UpdateIssueComment", "PATCH /repos/octo%20org/c%23%2Frepo/issues/comments/99 auth:Bearer token version:2026-03-10 accept:application/vnd.github+json application/json {\"body\":\"x\\ny\"}")]
    [InlineData("DeleteIssueComment", "DELETE /repos/octo%20org/c%23%2Frepo/issues/comments/99 auth:Bearer token version:2026-03-10 accept:application/vnd.github+json")]
    [InlineData("PinIssueComment", "PUT /repos/octo%20org/c%23%2Frepo/issues/comments/99/pin auth:Bearer token version:2026-03-10 accept:application/vnd.github+json")]
    [InlineData("UnpinIssueComment", "DELETE /repos/octo%20org/c%23%2Frepo/issues/comments/99/pin auth:Bearer token version:2026-03-10 accept:application/vnd.github+json")]
    [InlineData("MinimizeComment", "POST /graphql auth:Bearer token version:2022-11-28 accept:application/vnd.github+json application/json {\"query\":\"mutation($subjectId: ID!, $classifier: ReportedContentClassifiers!) { minimizeComment(input: { subjectId: $subjectId, classifier: $classifier }) { minimizedComment { isMinimized minimizedReason } } }\",\"variables\":{\"subjectId\":\"IC_node\",\"classifier\":\"OUTDATED\"}}")]
    [InlineData("UnminimizeComment", "POST /graphql auth:Bearer token version:2022-11-28 accept:application/vnd.github+json application/json {\"query\":\"mutation($subjectId: ID!) { unminimizeComment(input: { subjectId: $subjectId }) { unminimizedComment { isMinimized minimizedReason } } }\",\"variables\":{\"subjectId\":\"IC_node\"}}")]
    [InlineData("IssueReactions", "GET /repos/octo%20org/c%23%2Frepo/issues/7/reactions?per_page=50&page=2 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("IssueCommentReactions", "GET /repos/octo%20org/c%23%2Frepo/issues/comments/99/reactions?per_page=50&page=2 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("ReactToIssue", "POST /repos/octo%20org/c%23%2Frepo/issues/7/reactions auth:Bearer token version:2022-11-28 accept:application/vnd.github+json application/json {\"content\":\"\\u002B1\"}")]
    [InlineData("ReactToIssueComment", "POST /repos/octo%20org/c%23%2Frepo/issues/comments/99/reactions auth:Bearer token version:2022-11-28 accept:application/vnd.github+json application/json {\"content\":\"heart\"}")]
    [InlineData("DeleteIssueReaction", "DELETE /repos/octo%20org/c%23%2Frepo/issues/7/reactions/5 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("DeleteIssueCommentReaction", "DELETE /repos/octo%20org/c%23%2Frepo/issues/comments/99/reactions/5 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    public async Task Request_IsTheOneGitHubExpects(string call, string expected)
    {
        (string response, Func<GitHubClientService, Task> send) = Calls[call];
        using GitHubClientHarness harness = new(response);

        await send(harness.Client);

        Assert.Equal(expected, harness.Requests);
    }

    [Theory]
    [InlineData("Issues", "GitHubApiException: GitHub returned an empty issue list payload.")]
    [InlineData("IssuesWithEveryFilter", "GitHubApiException: GitHub returned an empty issue list payload.")]
    [InlineData("IssuesWithBlankFilters", "GitHubApiException: GitHub returned an empty issue list payload.")]
    [InlineData("CurrentUserIssues", "GitHubApiException: GitHub returned an empty current user issue list payload.")]
    [InlineData("CurrentUserIssuesWithEveryFilter", "GitHubApiException: GitHub returned an empty current user issue list payload.")]
    [InlineData("Issue", "GitHubApiException: GitHub returned an empty issue payload.")]
    [InlineData("IssueEvents", "GitHubApiException: GitHub returned an empty issue event list payload.")]
    [InlineData("CreateIssue", "GitHubApiException: GitHub returned an empty issue payload.")]
    [InlineData("CreateIssueWithoutBody", "GitHubApiException: GitHub returned an empty issue payload.")]
    [InlineData("UpdateIssue", "GitHubApiException: GitHub returned an empty issue payload.")]
    [InlineData("UpdateIssueWithNothing", "GitHubApiException: GitHub returned an empty issue payload.")]
    [InlineData("UpdateIssueMetadata", "GitHubApiException: GitHub returned an empty issue payload.")]
    [InlineData("ClearIssueMetadata", "GitHubApiException: GitHub returned an empty issue payload.")]
    [InlineData("IssueComments", "GitHubApiException: GitHub returned an empty issue comment list payload.")]
    [InlineData("CreateIssueComment", "GitHubApiException: GitHub returned an empty issue comment payload.")]
    [InlineData("UpdateIssueComment", "GitHubApiException: GitHub returned an empty issue comment payload.")]
    [InlineData("DeleteIssueComment", "completed")]
    [InlineData("PinIssueComment", "GitHubApiException: GitHub returned an empty pinned issue comment payload.")]
    [InlineData("UnpinIssueComment", "completed")]
    [InlineData("MinimizeComment", "GitHubApiException: GitHub GraphQL returned an empty payload.")]
    [InlineData("UnminimizeComment", "GitHubApiException: GitHub GraphQL returned an empty payload.")]
    [InlineData("IssueReactions", "GitHubApiException: GitHub returned an empty issue reaction list payload.")]
    [InlineData("IssueCommentReactions", "GitHubApiException: GitHub returned an empty issue comment reaction list payload.")]
    [InlineData("ReactToIssue", "completed")]
    [InlineData("ReactToIssueComment", "completed")]
    [InlineData("DeleteIssueReaction", "completed")]
    [InlineData("DeleteIssueCommentReaction", "completed")]
    public async Task EmptyReply_FailsOrCompletesAsBefore(string call, string expected)
    {
        (_, Func<GitHubClientService, Task> send) = Calls[call];
        using GitHubClientHarness harness = new("null");

        string outcome = await GitHubClientHarness.OutcomeAsync(() => send(harness.Client));

        Assert.Equal(expected, outcome);
    }

    private static GitHubIssueQueryOptions AllIssueFilters() => new()
    {
        State = "all",
        Sort = "created",
        Direction = "asc",
        Since = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(2)),
        Labels = "bug,help wanted",
        Milestone = "3",
        Assignee = "mona",
        Creator = "hubot",
        Mentioned = "octo cat",
        Filter = "all"
    };

    private static GitHubIssueQueryOptions BlankIssueFilters() => new()
    {
        State = "open",
        Labels = " ",
        Milestone = "",
        Assignee = " ",
        Creator = "",
        Mentioned = " ",
        Filter = ""
    };
}
