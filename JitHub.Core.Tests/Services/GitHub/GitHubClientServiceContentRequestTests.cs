using JitHub.Core.Services.GitHub;
using JitHub.Core.Tests.TestSupport;
using Xunit;

namespace JitHub.Core.Tests.Services.GitHub;

/// <summary>
/// Checks the request that each commit, check run, content, tree and README
/// method sends: method, path, query, sign-in, API version, Accept and body.
/// </summary>
public sealed class GitHubClientServiceContentRequestTests
{
    private const string Token = "token";
    private const string Owner = "octo org";
    private const string Name = "c#/repo";

    private static readonly Dictionary<string, (string Response, Func<GitHubClientService, Task> Call)> Calls = new()
    {
        ["Commits"] = ("[]", client => client.GetCommitsAsync(Token, Owner, Name, null, 30, 2)),
        ["CommitsOnABranch"] = ("[]", client => client.GetCommitsAsync(Token, Owner, Name, "feature/x y", 30)),
        ["CommitsWithBlankRef"] = ("[]", client => client.GetCommitsAsync(Token, Owner, Name, " ", 30)),
        ["Commit"] = ("{}", client => client.GetCommitAsync(Token, Owner, Name, "abc/def")),
        ["CommitComments"] = ("[]", client => client.GetCommitCommentsAsync(Token, Owner, Name, "abc", 50, 2)),
        ["CreateCommitComment"] = ("{}", client => client.CreateCommitCommentAsync(Token, Owner, Name, "abc", "body\r\nmore", "src/a b.cs", 4)),
        ["CreateCommitCommentWithBlankPath"] = ("{}", client => client.CreateCommitCommentAsync(Token, Owner, Name, "abc", "body", " ")),
        ["Compare"] = ("{}", client => client.CompareCommitsAsync(Token, Owner, Name, "main", "feature/x")),
        ["CheckRuns"] = ("{}", client => client.GetCheckRunsAsync(Token, Owner, Name, "abc", 50, 2)),
        ["CheckRunsWithEveryFilter"] = ("{}", client => client.GetCheckRunsAsync(Token, Owner, Name, "refs/heads/main", 50, 2, "build ci", "completed", "latest")),
        ["Content"] = ("{}", client => client.GetRepositoryContentAsync(Token, Owner, Name, "docs/read me.md", "v1/x")),
        ["ContentWithoutRef"] = ("{}", client => client.GetRepositoryContentAsync(Token, Owner, Name, "/docs//a#b/", " ")),
        ["RootContents"] = ("[]", client => client.GetRepositoryContentsAsync(Token, Owner, Name, null)),
        ["FolderContents"] = ("[]", client => client.GetRepositoryContentsAsync(Token, Owner, Name, "src", "main")),
        ["Blob"] = ("{}", client => client.GetBlobAsync(Token, Owner, Name, "sha 1")),
        ["Tree"] = ("{}", client => client.GetTreeAsync(Token, Owner, Name, "tree/sha", false)),
        ["RecursiveTree"] = ("{}", client => client.GetTreeAsync(Token, Owner, Name, "tree", true)),
        ["Readme"] = ("<p>hi</p>", client => client.GetRenderedReadmeHtmlAsync(Token, Owner, Name)),
        ["ReadmeAtARef"] = ("<p>hi</p>", client => client.GetRenderedReadmeHtmlAsync(Token, Owner, Name, "v1/x")),
        ["ReadmeWithBlankRef"] = ("<p>hi</p>", client => client.GetRenderedReadmeHtmlAsync(Token, Owner, Name, " ")),
    };

    [Theory]
    [InlineData("Commits", "GET /repos/octo%20org/c%23%2Frepo/commits?per_page=30&page=2 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("CommitsOnABranch", "GET /repos/octo%20org/c%23%2Frepo/commits?per_page=30&page=1&sha=feature%2Fx%20y auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("CommitsWithBlankRef", "GET /repos/octo%20org/c%23%2Frepo/commits?per_page=30&page=1 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("Commit", "GET /repos/octo%20org/c%23%2Frepo/commits/abc%2Fdef auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("CommitComments", "GET /repos/octo%20org/c%23%2Frepo/commits/abc/comments?per_page=50&page=2 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("CreateCommitComment", "POST /repos/octo%20org/c%23%2Frepo/commits/abc/comments auth:Bearer token version:2022-11-28 accept:application/vnd.github+json application/json {\"body\":\"body\\nmore\",\"path\":\"src/a b.cs\",\"position\":4}")]
    [InlineData("CreateCommitCommentWithBlankPath", "POST /repos/octo%20org/c%23%2Frepo/commits/abc/comments auth:Bearer token version:2022-11-28 accept:application/vnd.github+json application/json {\"body\":\"body\"}")]
    [InlineData("Compare", "GET /repos/octo%20org/c%23%2Frepo/compare/main...feature%2Fx auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("CheckRuns", "GET /repos/octo%20org/c%23%2Frepo/commits/abc/check-runs?per_page=50&page=2 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("CheckRunsWithEveryFilter", "GET /repos/octo%20org/c%23%2Frepo/commits/refs%2Fheads%2Fmain/check-runs?per_page=50&page=2&check_name=build%20ci&status=completed&filter=latest auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("Content", "GET /repos/octo%20org/c%23%2Frepo/contents/docs/read%20me.md?ref=v1%2Fx auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("ContentWithoutRef", "GET /repos/octo%20org/c%23%2Frepo/contents/docs/a%23b auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("RootContents", "GET /repos/octo%20org/c%23%2Frepo/contents auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("FolderContents", "GET /repos/octo%20org/c%23%2Frepo/contents/src?ref=main auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("Blob", "GET /repos/octo%20org/c%23%2Frepo/git/blobs/sha%201 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("Tree", "GET /repos/octo%20org/c%23%2Frepo/git/trees/tree%2Fsha auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("RecursiveTree", "GET /repos/octo%20org/c%23%2Frepo/git/trees/tree?recursive=1 auth:Bearer token version:2022-11-28 accept:application/vnd.github+json")]
    [InlineData("Readme", "GET /repos/octo%20org/c%23%2Frepo/readme auth:Bearer token version:2022-11-28 accept:application/vnd.github.html+json")]
    [InlineData("ReadmeAtARef", "GET /repos/octo%20org/c%23%2Frepo/readme?ref=v1%2Fx auth:Bearer token version:2022-11-28 accept:application/vnd.github.html+json")]
    [InlineData("ReadmeWithBlankRef", "GET /repos/octo%20org/c%23%2Frepo/readme auth:Bearer token version:2022-11-28 accept:application/vnd.github.html+json")]
    public async Task Request_IsTheOneGitHubExpects(string call, string expected)
    {
        (string response, Func<GitHubClientService, Task> send) = Calls[call];
        using GitHubClientHarness harness = new(response);

        await send(harness.Client);

        Assert.Equal(expected, harness.Requests);
    }

    [Theory]
    [InlineData("Commits", "GitHubApiException: GitHub returned an empty commit list payload.")]
    [InlineData("CommitsOnABranch", "GitHubApiException: GitHub returned an empty commit list payload.")]
    [InlineData("CommitsWithBlankRef", "GitHubApiException: GitHub returned an empty commit list payload.")]
    [InlineData("Commit", "GitHubApiException: GitHub returned an empty commit payload.")]
    [InlineData("CommitComments", "GitHubApiException: GitHub returned an empty commit comment list payload.")]
    [InlineData("CreateCommitComment", "GitHubApiException: GitHub returned an empty commit comment payload.")]
    [InlineData("CreateCommitCommentWithBlankPath", "GitHubApiException: GitHub returned an empty commit comment payload.")]
    [InlineData("Compare", "GitHubApiException: GitHub returned an empty compare result payload.")]
    [InlineData("CheckRuns", "GitHubApiException: GitHub returned an empty check run list payload.")]
    [InlineData("CheckRunsWithEveryFilter", "GitHubApiException: GitHub returned an empty check run list payload.")]
    [InlineData("Content", "GitHubApiException: GitHub returned an empty repository content payload.")]
    [InlineData("ContentWithoutRef", "GitHubApiException: GitHub returned an empty repository content payload.")]
    [InlineData("RootContents", "GitHubApiException: GitHub returned an empty repository content list payload.")]
    [InlineData("FolderContents", "GitHubApiException: GitHub returned an empty repository content list payload.")]
    [InlineData("Blob", "GitHubApiException: GitHub returned an empty blob payload.")]
    [InlineData("Tree", "GitHubApiException: GitHub returned an empty git tree payload.")]
    [InlineData("RecursiveTree", "GitHubApiException: GitHub returned an empty git tree payload.")]
    [InlineData("Readme", "completed")]
    [InlineData("ReadmeAtARef", "completed")]
    [InlineData("ReadmeWithBlankRef", "completed")]
    public async Task EmptyReply_FailsOrCompletesAsBefore(string call, string expected)
    {
        (_, Func<GitHubClientService, Task> send) = Calls[call];
        using GitHubClientHarness harness = new("null");

        string outcome = await GitHubClientHarness.OutcomeAsync(() => send(harness.Client));

        Assert.Equal(expected, outcome);
    }
}
