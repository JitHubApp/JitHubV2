using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using JitHub.Core.Services.GitHub;
using JitHub.Core.Services.GitHub.Transport;
using JitHub.Core.Tests.TestSupport;
using Xunit;

namespace JitHub.Core.Tests.Services.GitHub;

/// <summary>
/// Checks the exceptions the client throws for failed requests and for replies
/// it can't read: the status, GitHub's message, the size limit on error bodies,
/// cancellation, and rate limits with the time to wait.
/// <see cref="GitHubClientRateLimitTests"/> checks more of those waits.
/// </summary>
public sealed class GitHubClientServiceErrorTests
{
    private const string Token = "token";
    private const int ErrorBodyLimit = 64 * 1024;

    [Fact]
    public async Task Unauthorized_IsASignInErrorForTheRejectedToken()
    {
        using GitHubClientHarness harness = new("{\"message\":\"Bad credentials\"}", HttpStatusCode.Unauthorized);

        GitHubAuthenticationException error = await Assert.ThrowsAsync<GitHubAuthenticationException>(
            () => harness.Client.GetRepositoryAsync(Token, "octo", "repo"));

        Assert.Equal(HttpStatusCode.Unauthorized, error.StatusCode);
        Assert.Equal("Bad credentials", error.Message);
        Assert.Equal(new GitHubAuthenticationException(string.Empty, Token).RejectedTokenFingerprint, error.RejectedTokenFingerprint);
    }

    [Fact]
    public async Task Unauthorized_WithThePublicTokenNamesNoToken()
    {
        using GitHubClientHarness harness = new("{\"message\":\"Requires authentication\"}", HttpStatusCode.Unauthorized);

        GitHubAuthenticationException error = await Assert.ThrowsAsync<GitHubAuthenticationException>(
            () => harness.Client.GetCurrentUserAsync(GitHubClientService.PublicAccessToken));

        Assert.Null(error.RejectedTokenFingerprint);
    }

    [Fact]
    public async Task Failure_ShowsGitHubsMessage()
    {
        using GitHubClientHarness harness = new("{\"message\":\"Not Found\"}", HttpStatusCode.NotFound);

        GitHubApiException error = await Assert.ThrowsAsync<GitHubApiException>(
            () => harness.Client.GetRepositoryAsync(Token, "octo", "repo"));

        Assert.Equal(typeof(GitHubApiException), error.GetType());
        Assert.Equal(HttpStatusCode.NotFound, error.StatusCode);
        Assert.Equal("Not Found", error.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html>Server error</html>")]
    [InlineData("{\"message\":\" \"}")]
    [InlineData("{\"message\":5}")]
    [InlineData("{}")]
    public async Task Failure_WithoutAMessageNamesTheStatus(string body)
    {
        using GitHubClientHarness harness = new(_ => new HttpResponseMessage(HttpStatusCode.BadGateway)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        });

        GitHubApiException error = await Assert.ThrowsAsync<GitHubApiException>(
            () => harness.Client.GetRepositoryAsync(Token, "octo", "repo"));

        Assert.Equal(HttpStatusCode.BadGateway, error.StatusCode);
        Assert.Equal("GitHub request failed with status code 502.", error.Message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Failure_ReadsAnErrorBodyUpToTheLimit(bool declaresItsLength)
    {
        byte[] body = ErrorBody(ErrorBodyLimit);
        using GitHubClientHarness harness = new(_ => ErrorResponse(body, declaresItsLength));

        GitHubApiException error = await Assert.ThrowsAsync<GitHubApiException>(
            () => harness.Client.GetRepositoryAsync(Token, "octo", "repo"));

        Assert.Equal("Too big", error.Message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Failure_IgnoresAnErrorBodyOverTheLimit(bool declaresItsLength)
    {
        byte[] body = ErrorBody(ErrorBodyLimit + 1);
        using GitHubClientHarness harness = new(_ => ErrorResponse(body, declaresItsLength));

        GitHubApiException error = await Assert.ThrowsAsync<GitHubApiException>(
            () => harness.Client.GetRepositoryAsync(Token, "octo", "repo"));

        Assert.Equal("GitHub request failed with status code 500.", error.Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Failure_AfterCancellationIsACancellation(bool bodyIsOverTheLimit)
    {
        using CancellationTokenSource cancellation = new();
        using GitHubClientHarness harness = new(_ =>
        {
            cancellation.Cancel();
            return bodyIsOverTheLimit
                ? ErrorResponse(ErrorBody(ErrorBodyLimit + 1), declaresItsLength: true)
                : GitHubClientHarness.Json("{\"message\":\"Server error\"}", HttpStatusCode.InternalServerError);
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => harness.Client.GetRepositoryAsync(Token, "octo", "repo", cancellation.Token));
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "API rate limit exceeded for user ID 1.")]
    [InlineData(HttpStatusCode.Forbidden, "You have triggered an ABUSE DETECTION mechanism.")]
    [InlineData(HttpStatusCode.TooManyRequests, "Slow down")]
    public async Task RateLimit_WithoutTimingHeadersWaitsTheDefaultTime(HttpStatusCode status, string message)
    {
        using GitHubClientHarness harness = new($"{{\"message\":\"{message}\"}}", status);

        GitHubRateLimitException error = await Assert.ThrowsAsync<GitHubRateLimitException>(
            () => harness.Client.GetRepositoryAsync(Token, "octo", "repo"));

        Assert.Equal(status, error.StatusCode);
        Assert.Equal(message, error.Message);
        Assert.Equal(GitHubRetryPolicy.DefaultSecondaryRateLimitDelay, error.RetryDelay);
    }

    [Fact]
    public async Task RateLimit_RetryAfterOnAnyStatusIsARateLimit()
    {
        using GitHubClientHarness harness = new(_ =>
        {
            HttpResponseMessage response = GitHubClientHarness.Json("{\"message\":\"Unavailable\"}", HttpStatusCode.ServiceUnavailable);
            response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(30));
            return response;
        });

        GitHubRateLimitException error = await Assert.ThrowsAsync<GitHubRateLimitException>(
            () => harness.Client.GetRepositoryAsync(Token, "octo", "repo"));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, error.StatusCode);
        Assert.Equal(TimeSpan.FromSeconds(30), error.RetryDelay);
    }

    [Fact]
    public async Task RateLimit_RetryAfterADateThatHasPassedWaitsNoTime()
    {
        using GitHubClientHarness harness = new(_ =>
        {
            HttpResponseMessage response = GitHubClientHarness.Json("{\"message\":\"Slow down\"}", HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new RetryConditionHeaderValue(DateTimeOffset.UtcNow.AddMinutes(-5));
            return response;
        });

        GitHubRateLimitException error = await Assert.ThrowsAsync<GitHubRateLimitException>(
            () => harness.Client.GetRepositoryAsync(Token, "octo", "repo"));

        Assert.Equal(TimeSpan.Zero, error.RetryDelay);
    }

    [Theory]
    [InlineData("99999999999999", 60)]
    [InlineData("soon", 60)]
    [InlineData("1", 0)]
    public async Task RateLimit_ResetTimeThatCantBeUsedFallsBack(string reset, int expectedSeconds)
    {
        using GitHubClientHarness harness = new(_ =>
        {
            HttpResponseMessage response = GitHubClientHarness.Json("{\"message\":\"Limit reached\"}", HttpStatusCode.Forbidden);
            response.Headers.TryAddWithoutValidation("X-RateLimit-Remaining", "0");
            response.Headers.TryAddWithoutValidation("X-RateLimit-Reset", reset);
            return response;
        });

        GitHubRateLimitException error = await Assert.ThrowsAsync<GitHubRateLimitException>(
            () => harness.Client.GetRepositoryAsync(Token, "octo", "repo"));

        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), error.RetryDelay);
    }

    [Fact]
    public async Task RateLimit_WaitsOneSecondPastTheResetTime()
    {
        DateTimeOffset reset = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.AddMinutes(2).ToUnixTimeSeconds());
        using GitHubClientHarness harness = new(_ =>
        {
            HttpResponseMessage response = GitHubClientHarness.Json("{\"message\":\"Limit reached\"}", HttpStatusCode.Forbidden);
            response.Headers.TryAddWithoutValidation("X-RateLimit-Remaining", "0");
            response.Headers.TryAddWithoutValidation(
                "X-RateLimit-Reset",
                reset.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture));
            return response;
        });

        DateTimeOffset before = DateTimeOffset.UtcNow;
        GitHubRateLimitException error = await Assert.ThrowsAsync<GitHubRateLimitException>(
            () => harness.Client.GetRepositoryAsync(Token, "octo", "repo"));
        DateTimeOffset after = DateTimeOffset.UtcNow;

        TimeSpan oneSecond = TimeSpan.FromSeconds(1);
        Assert.InRange(error.RetryDelay, reset - after + oneSecond, reset - before + oneSecond);
    }

    [Fact]
    public async Task RateLimit_ForbiddenWithRequestsLeftIsNotARateLimit()
    {
        using GitHubClientHarness harness = new(_ =>
        {
            HttpResponseMessage response = GitHubClientHarness.Json("{\"message\":\"Resource not accessible\"}", HttpStatusCode.Forbidden);
            response.Headers.TryAddWithoutValidation("X-RateLimit-Remaining", "10");
            return response;
        });

        GitHubApiException error = await Assert.ThrowsAsync<GitHubApiException>(
            () => harness.Client.GetRepositoryAsync(Token, "octo", "repo"));

        Assert.Equal(typeof(GitHubApiException), error.GetType());
    }

    [Theory]
    [InlineData("{", "invalid")]
    [InlineData("[]", "invalid")]
    public async Task Reply_ThatCantBeReadNamesWhatWasExpected(string json, string problem)
    {
        using GitHubClientHarness harness = new(json);

        GitHubApiException error = await Assert.ThrowsAsync<GitHubApiException>(
            () => harness.Client.GetRepositoryAsync(Token, "octo", "repo"));

        Assert.Equal(HttpStatusCode.OK, error.StatusCode);
        Assert.StartsWith($"GitHub returned an {problem} repository payload: ", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reply_InAFormThatIsNotSupportedNamesWhatWasExpected()
    {
        using GitHubClientHarness harness = new(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ThrowingHttpContent(new NotSupportedException("Unknown form."))
        });

        GitHubApiException error = await Assert.ThrowsAsync<GitHubApiException>(
            () => harness.Client.GetRepositoryAsync(Token, "octo", "repo"));

        Assert.Equal(HttpStatusCode.OK, error.StatusCode);
        Assert.Equal("GitHub returned an unsupported repository payload: Unknown form.", error.Message);
    }

    private static byte[] ErrorBody(int length)
    {
        const string start = "{\"message\":\"Too big\"}";
        return Encoding.UTF8.GetBytes(start + new string(' ', length - start.Length));
    }

    private static HttpResponseMessage ErrorResponse(byte[] body, bool declaresItsLength) =>
        new(HttpStatusCode.InternalServerError)
        {
            Content = declaresItsLength ? new ByteArrayContent(body) : new UnsizedHttpContent(body)
        };
}
