using System.Net.Http.Headers;
using JitHub.Core.Services.Authentication;
using JitHub.Core.Services.GitHub;
using JitHub.Core.Tests.TestSupport;
using Xunit;

namespace JitHub.Core.Tests.Services.GitHub;

/// <summary>
/// Checks the address and headers the client sets up on its HttpClient, and the
/// public access token it shares with sign-in.
/// </summary>
public sealed class GitHubClientServiceConnectionTests
{
    [Fact]
    public async Task NewHttpClient_GetsGitHubsAddressAndHeaders()
    {
        using GitHubClientHarness harness = new("{}");

        await harness.Client.GetCurrentUserAsync("token");

        RecordedHttpRequest request = Assert.Single(harness.Handler.Requests);
        Assert.Equal("https://api.github.com/user", request.Uri.AbsoluteUri);
        Assert.Equal("JitHub/1.0", request.UserAgent);
        Assert.Equal("application/vnd.github+json", request.Accept);
        Assert.Equal("2022-11-28", request.ApiVersion);
    }

    [Fact]
    public async Task HttpClientSettings_AreKept()
    {
        ScriptedHttpMessageHandler handler = new(request => GitHubClientHarness.Json(request.Uri.AbsolutePath.EndsWith("/comments", StringComparison.Ordinal) ? "[]" : "{}"));
        using HttpClient httpClient = new(handler) { BaseAddress = new Uri("https://github.example.test/api/v3/") };
        httpClient.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Custom", "2"));
        httpClient.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("text/plain"));
        httpClient.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2020-01-01");
        GitHubClientService client = new(httpClient);

        await client.GetCurrentUserAsync("token");
        await client.GetIssueCommentsAsync("token", "octo", "repo", 7);

        Assert.Equal(
            "GET /api/v3/user auth:Bearer token version:2020-01-01 accept:text/plain | " +
            "GET /api/v3/repos/octo/repo/issues/7/comments?sort=created&direction=asc&per_page=100&page=1 auth:Bearer token version:2026-03-10 accept:text/plain",
            string.Join(" | ", handler.Requests.Select(GitHubClientHarness.Describe)));
        Assert.All(handler.Requests, request => Assert.Equal("https://github.example.test", request.Uri.GetLeftPart(UriPartial.Authority)));
        Assert.All(handler.Requests, request => Assert.Equal("Custom/2", request.UserAgent));
    }

    [Fact]
    public void MissingHttpClient_IsRejected()
    {
        ArgumentNullException error = Assert.Throws<ArgumentNullException>(() => new GitHubClientService(null!));

        Assert.Equal("httpClient", error.ParamName);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("token")]
    [InlineData(GitHubAuthenticationConstants.PublicAccessToken)]
    public void PublicAccessToken_IsTheOneSignInUses(string? token)
    {
        Assert.Equal(GitHubAuthenticationConstants.PublicAccessToken, GitHubClientService.PublicAccessToken);
        Assert.Equal(GitHubAuthenticationConstants.IsPublicAccessToken(token), GitHubClientService.IsPublicAccessToken(token));
    }
}
