using System.Net;
using System.Net.Http.Headers;
using System.Text;
using JitHub.Core.Models.GitHub.Commits;
using JitHub.Core.Models.GitHub.Issues;
using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.Services.GitHub;
using JitHub.Core.Services.GitHub.Transport;
using JitHub.Core.Services.PullRequests;
using JitHub.Core.Tests.TestSupport;
using Xunit;

namespace JitHub.Core.Tests.Services.GitHub;

/// <summary>
/// Checks how the client reads GitHub's replies: status codes that mean yes or
/// no, results it filters or combines, and when it reads the README again
/// without signing in.
/// </summary>
public sealed class GitHubClientServiceResponseTests
{
    private const string Token = "token";

    [Theory]
    [InlineData(HttpStatusCode.NoContent, true)]
    [InlineData(HttpStatusCode.OK, true)]
    [InlineData(HttpStatusCode.NotFound, false)]
    public async Task Starred_IsReadFromTheStatus(HttpStatusCode status, bool expected)
    {
        using GitHubClientHarness harness = new("{}", status);

        Assert.Equal(expected, await harness.Client.IsRepositoryStarredAsync(Token, "octo", "repo"));
    }

    [Theory]
    [InlineData(HttpStatusCode.NoContent, true)]
    [InlineData(HttpStatusCode.OK, true)]
    [InlineData(HttpStatusCode.NotFound, false)]
    public async Task Collaborator_IsReadFromTheStatus(HttpStatusCode status, bool expected)
    {
        using GitHubClientHarness harness = new("{}", status);

        Assert.Equal(expected, await harness.Client.IsCollaboratorAsync(Token, "octo", "repo", "mona"));
    }

    [Fact]
    public async Task Collaborator_WithABlankLoginIsNoWithoutAsking()
    {
        using GitHubClientHarness harness = new("{}");

        Assert.False(await harness.Client.IsCollaboratorAsync(Token, "octo", "repo", " "));
        Assert.Empty(harness.Handler.Requests);
    }

    [Theory]
    [InlineData("starred")]
    [InlineData("collaborator")]
    [InlineData("unstar")]
    [InlineData("unwatch")]
    [InlineData("watched")]
    public async Task YesNoChecks_StillFailOnOtherErrors(string call)
    {
        using GitHubClientHarness harness = new("{\"message\":\"Server error\"}", HttpStatusCode.InternalServerError);

        GitHubApiException error = await Assert.ThrowsAsync<GitHubApiException>(() => call switch
        {
            "starred" => harness.Client.IsRepositoryStarredAsync(Token, "octo", "repo"),
            "collaborator" => harness.Client.IsCollaboratorAsync(Token, "octo", "repo", "mona"),
            "unstar" => harness.Client.UnstarRepositoryAsync(Token, "octo", "repo"),
            "unwatch" => harness.Client.UnwatchRepositoryAsync(Token, "octo", "repo"),
            _ => harness.Client.IsRepositoryWatchedAsync(Token, "octo", "repo")
        });

        Assert.Equal(HttpStatusCode.InternalServerError, error.StatusCode);
        Assert.Equal("Server error", error.Message);
    }

    [Fact]
    public async Task UnstarAndUnwatch_IgnoreNotFound()
    {
        using GitHubClientHarness harness = new("{\"message\":\"Not Found\"}", HttpStatusCode.NotFound);

        await harness.Client.UnstarRepositoryAsync(Token, "octo", "repo");
        await harness.Client.UnwatchRepositoryAsync(Token, "octo", "repo");

        Assert.Equal(2, harness.Handler.Requests.Count);
    }

    [Theory]
    [InlineData("{\"subscribed\":true,\"ignored\":false}", HttpStatusCode.OK, true)]
    [InlineData("{\"subscribed\":true,\"ignored\":true}", HttpStatusCode.OK, false)]
    [InlineData("{\"subscribed\":false,\"ignored\":false}", HttpStatusCode.OK, false)]
    [InlineData("{\"message\":\"Not Found\"}", HttpStatusCode.NotFound, false)]
    public async Task Watched_NeedsASubscriptionThatIsNotIgnored(string json, HttpStatusCode status, bool expected)
    {
        using GitHubClientHarness harness = new(json, status);

        Assert.Equal(expected, await harness.Client.IsRepositoryWatchedAsync(Token, "octo", "repo"));
    }

    [Fact]
    public async Task IssueLists_LeaveOutPullRequestsUnlessAsked()
    {
        using GitHubClientHarness harness = new("[{\"number\":1},{\"number\":2,\"pull_request\":{}},{\"number\":3}]");

        IReadOnlyList<GitHubIssue> issues = await harness.Client.GetIssuesAsync(Token, "octo", "repo", 30);
        IReadOnlyList<GitHubIssue> everything = await harness.Client.GetIssuesAsync(
            Token, "octo", "repo", 30, includePullRequests: true);
        IReadOnlyList<GitHubIssue> mine = await harness.Client.GetCurrentUserIssuesAsync(Token, 30);

        Assert.Equal([1, 3], issues.Select(issue => issue.Number));
        Assert.Equal([1, 2, 3], everything.Select(issue => issue.Number));
        Assert.Equal([1, 3], mine.Select(issue => issue.Number));
    }

    [Fact]
    public async Task CheckRuns_AreTheListInsideTheReply()
    {
        using GitHubClientHarness harness = new("{\"total_count\":2,\"check_runs\":[{\"id\":5},{\"id\":6}]}");

        IReadOnlyList<GitHubCheckRun> runs = await harness.Client.GetCheckRunsAsync(Token, "octo", "repo", "abc");

        Assert.Equal([5L, 6L], runs.Select(run => run.Id));
    }

    [Theory]
    [InlineData("repo, read:org,, ,admin:org", new[] { "admin:org", "read:org", "repo" })]
    [InlineData(null, new string[0])]
    public async Task TokenScopes_AreReadFromTheHeader(string? header, string[] expected)
    {
        using GitHubClientHarness harness = new(_ =>
        {
            HttpResponseMessage response = GitHubClientHarness.Json("{}");
            if (header is not null)
            {
                response.Headers.TryAddWithoutValidation("X-OAuth-Scopes", header);
            }

            return response;
        });

        IReadOnlySet<string> scopes = await harness.Client.GetTokenScopesAsync(Token);

        Assert.Equal(expected, scopes.Order(StringComparer.Ordinal));
        Assert.False(scopes.Contains("REPO"));
    }

    [Theory]
    [InlineData(3, new long[] { 2, 1, 3 })]
    [InlineData(2, new long[] { 2, 1 })]
    public async Task Search_PutsTheExactRepositoryFirstOnce(int pageSize, long[] expected)
    {
        using GitHubClientHarness harness = new(request => request.Uri.AbsolutePath == "/repos/octo/hello"
            ? GitHubClientHarness.Json("{\"id\":2}")
            : GitHubClientHarness.Json("{\"items\":[{\"id\":1},{\"id\":2},{\"id\":3}]}"));

        IReadOnlyList<GitHubRepository> results = await harness.Client.SearchRepositoriesAsync(Token, "octo/hello", pageSize);

        Assert.Equal(expected, results.Select(repository => repository.Id));
    }

    [Theory]
    [InlineData("not found")]
    [InlineData("network")]
    [InlineData("bad reply")]
    public async Task Search_KeepsTheSearchResultsWhenTheExactLookupFails(string failure)
    {
        using GitHubClientHarness harness = new(request =>
        {
            if (request.Uri.AbsolutePath != "/repos/octo/hello")
            {
                return GitHubClientHarness.Json("{\"items\":[{\"id\":1},{\"id\":3}]}");
            }

            return failure switch
            {
                "not found" => GitHubClientHarness.Json("{\"message\":\"Not Found\"}", HttpStatusCode.NotFound),
                "network" => throw new HttpRequestException("offline"),
                _ => GitHubClientHarness.Json("{")
            };
        });

        IReadOnlyList<GitHubRepository> results = await harness.Client.SearchRepositoriesAsync(Token, "octo/hello", 10);

        Assert.Equal([1L, 3L], results.Select(repository => repository.Id));
        Assert.Equal(2, harness.Handler.Requests.Count);
    }

    [Fact]
    public async Task Search_FailsWhenTheSearchFails()
    {
        using GitHubClientHarness harness = new(request => request.Uri.AbsolutePath == "/repos/octo/hello"
            ? GitHubClientHarness.Json("{\"id\":2}")
            : GitHubClientHarness.Json("{\"message\":\"Validation Failed\"}", HttpStatusCode.UnprocessableEntity));

        GitHubApiException error = await Assert.ThrowsAsync<GitHubApiException>(
            () => harness.Client.SearchRepositoriesAsync(Token, "octo/hello", 10));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, error.StatusCode);
    }

    [Fact]
    public async Task Readme_IsReadAsUtf8()
    {
        using GitHubClientHarness harness = new(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(Encoding.UTF8.GetBytes("<p>café ✓</p>"))
        });

        Assert.Equal("<p>café ✓</p>", await harness.Client.GetRenderedReadmeHtmlAsync(Token, "octo", "repo"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Readme_OverEightMegabytesIsRejected(bool declaresItsLength)
    {
        byte[] body = new byte[(8 * 1024 * 1024) + 1];
        using GitHubClientHarness harness = new(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = declaresItsLength ? new ByteArrayContent(body) : new UnsizedHttpContent(body)
        });

        InvalidDataException error = await Assert.ThrowsAsync<InvalidDataException>(
            () => harness.Client.GetRenderedReadmeHtmlAsync(Token, "octo", "repo"));

        Assert.Equal("Rendered README exceeds the safe response budget.", error.Message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Readme_OfExactlyEightMegabytesIsRead(bool declaresItsLength)
    {
        byte[] body = Enumerable.Repeat((byte)'a', 8 * 1024 * 1024).ToArray();
        using GitHubClientHarness harness = new(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = declaresItsLength ? new ByteArrayContent(body) : new UnsizedHttpContent(body)
        });

        string html = await harness.Client.GetRenderedReadmeHtmlAsync(Token, "octo", "repo");

        Assert.Equal(body.Length, html.Length);
    }

    [Fact]
    public async Task Readme_IsReadAgainWithoutSignInWhenForbiddenWithRequestsLeft()
    {
        using GitHubClientHarness harness = new(request => request.Authorization is null
            ? GitHubClientHarness.Json("\"public\"")
            : Forbidden(remaining: "5"));

        string html = await harness.Client.GetRenderedReadmeHtmlAsync(Token, "octo", "repo", "main");

        Assert.Equal("\"public\"", html);
        Assert.Equal(
            "GET /repos/octo/repo/readme?ref=main auth:Bearer token version:2022-11-28 accept:application/vnd.github.html+json | " +
            "GET /repos/octo/repo/readme?ref=main auth:- version:2022-11-28 accept:application/vnd.github.html+json",
            harness.Requests);
    }

    [Theory]
    [InlineData("public token")]
    [InlineData("no requests left")]
    [InlineData("retry after")]
    [InlineData("not found")]
    public async Task Readme_IsNotReadAgainWithoutSignInOtherwise(string reason)
    {
        using GitHubClientHarness harness = new(_ => reason switch
        {
            "no requests left" => Forbidden(remaining: "0"),
            "retry after" => Forbidden(retryAfter: TimeSpan.FromSeconds(30)),
            "not found" => GitHubClientHarness.Json("{\"message\":\"Not Found\"}", HttpStatusCode.NotFound),
            _ => Forbidden()
        });
        string token = reason == "public token" ? GitHubClientService.PublicAccessToken : Token;

        await Assert.ThrowsAnyAsync<GitHubApiException>(
            () => harness.Client.GetRenderedReadmeHtmlAsync(token, "octo", "repo"));

        Assert.Single(harness.Handler.Requests);
    }

    [Fact]
    public async Task Readme_KeepsTheSignedInErrorWhenTheSecondReadFails()
    {
        using GitHubClientHarness harness = new(request => request.Authorization is null
            ? GitHubClientHarness.Json("{\"message\":\"Not Found\"}", HttpStatusCode.NotFound)
            : Forbidden());

        GitHubApiException error = await Assert.ThrowsAsync<GitHubApiException>(
            () => harness.Client.GetRenderedReadmeHtmlAsync(Token, "octo", "repo"));

        Assert.Equal(HttpStatusCode.Forbidden, error.StatusCode);
        Assert.Equal("Blocked by an IP allow list", error.Message);
        Assert.Equal(2, harness.Handler.Requests.Count);
    }

    [Fact]
    public async Task Review_IsCheckedBeforeItIsSent()
    {
        using GitHubClientHarness harness = new("{}");

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => harness.Client.CreatePullRequestReviewAsync(Token, "octo", "repo", 12, null!));
        ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Client.CreatePullRequestReviewAsync(
                Token,
                "octo",
                "repo",
                12,
                new PullRequestReviewSubmission(PullRequestReviewDecision.RequestChanges, " ")));

        Assert.Equal("submission", error.ParamName);
        Assert.Empty(harness.Handler.Requests);
    }

    private static HttpResponseMessage Forbidden(string? remaining = null, TimeSpan? retryAfter = null)
    {
        HttpResponseMessage response = GitHubClientHarness.Json(
            "{\"message\":\"Blocked by an IP allow list\"}",
            HttpStatusCode.Forbidden);
        if (remaining is not null)
        {
            response.Headers.TryAddWithoutValidation("X-RateLimit-Remaining", remaining);
        }

        if (retryAfter is TimeSpan delay)
        {
            response.Headers.RetryAfter = new RetryConditionHeaderValue(delay);
        }

        return response;
    }
}
