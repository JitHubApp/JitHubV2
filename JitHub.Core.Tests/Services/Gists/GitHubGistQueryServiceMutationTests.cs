using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using JitHub.Core.Helpers;
using JitHub.Core.Models.GitHub.Gists;
using JitHub.Core.Services.Authentication;
using JitHub.Core.Services.Gists;
using JitHub.Core.Services.GitHub;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.GitHub.Transport;
using JitHub.Core.Tests.TestSupport;
using Xunit;
using static JitHub.Core.Tests.TestSupport.GistQueryServiceHarness;

namespace JitHub.Core.Tests.Services.Gists;

/// <summary>
/// Covers creating, editing and deleting Gists on GitHub, and what is saved
/// locally after GitHub accepts each change.
/// </summary>
public sealed class GitHubGistQueryServiceMutationTests
{
    [Fact]
    public async Task Create_SendsAnAuthenticatedRequestAndSavesTheResult()
    {
        GistQueryServiceHarness harness = new(http: static _ => GistJson(Gist("new", "created"), HttpStatusCode.Created));

        GistMutationResult<GitHubGist> result = await harness.Service.CreateAsync(
            "token",
            "42",
            CreateRequest("created", "a.cs"));

        RecordedHttpRequest request = Assert.Single(harness.Http.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.github.com/gists", request.Uri.AbsoluteUri);
        Assert.Equal("Bearer token", request.Authorization);
        Assert.Equal("application/vnd.github+json", request.Accept);
        Assert.Equal("JitHub/1.0", request.UserAgent);
        Assert.Equal("2022-11-28", request.ApiVersion);
        Assert.Equal("application/json", request.ContentType);
        Assert.Contains("\"description\":\"created\"", request.Body, StringComparison.Ordinal);
        Assert.Contains("a.cs", request.Body, StringComparison.Ordinal);
        Assert.Equal([new RecordedQueueRequest("42", "42:gist:create", GitHubRequestPriority.Mutation)], harness.Queue.Requests);

        Assert.Equal("new", result.Value.Id);
        Assert.Equal(GistMutationDurability.Durable, result.Durability);
        GistMutationJournalEntry saved = Assert.Single(harness.Journal.Entries("42"));
        Assert.Equal(GistMutationKind.Created, saved.Kind);
        Assert.Equal("new", saved.GistId);
        Assert.Same(result.Value, saved.Gist);
        RecordedCacheWrite write = Assert.Single(harness.Cache.Writes);
        Assert.Equal("token", write.AccessToken);
        Assert.Equal("42", write.UserId);
        Assert.Equal("gists/new", write.RelativePath);
        Assert.Equal(GitHubCachePolicy.MutableResource, write.ResourceKind);
        Assert.Equal([GistCacheTagPolicy.Detail("42", "new")], write.Tags);
        Assert.Equal(GitHubRequestPriority.Visible, write.Priority);
        Assert.Same(result.Value, write.Value);
        Assert.Empty(harness.Queries.Invalidations);
    }

    [Fact]
    public async Task Update_SendsAPatchForTheTrimmedGist()
    {
        GistQueryServiceHarness harness = new(http: static _ => GistJson(Gist("a b", "updated")));

        GistMutationResult<GitHubGist> result = await harness.Service.UpdateAsync(
            "token",
            "42",
            " a b ",
            new GitHubGistUpdateRequest
            {
                Description = "updated",
                Files = new Dictionary<string, GitHubGistFileUpdateRequest?>
                {
                    ["old.txt"] = new() { Filename = "new.txt", Content = "text" },
                    ["gone.txt"] = null
                }
            });

        RecordedHttpRequest request = Assert.Single(harness.Http.Requests);
        Assert.Equal(HttpMethod.Patch, request.Method);
        Assert.Equal("https://api.github.com/gists/a%20b", request.Uri.AbsoluteUri);
        Assert.Equal("Bearer token", request.Authorization);
        Assert.Contains("\"gone.txt\":null", request.Body, StringComparison.Ordinal);
        Assert.Equal([new RecordedQueueRequest("42", "42:gist:update-a b", GitHubRequestPriority.Mutation)], harness.Queue.Requests);

        Assert.Equal(GistMutationDurability.Durable, result.Durability);
        GistMutationJournalEntry saved = Assert.Single(harness.Journal.Entries("42"));
        Assert.Equal(GistMutationKind.Updated, saved.Kind);
        Assert.Equal("a b", saved.GistId);
        RecordedCacheWrite write = Assert.Single(harness.Cache.Writes);
        Assert.Equal("gists/a%20b", write.RelativePath);
        Assert.Equal([GistCacheTagPolicy.Detail("42", "a b")], write.Tags);
    }

    [Fact]
    public async Task Delete_SendsADeleteAndSavesItWithoutCaching()
    {
        GistQueryServiceHarness harness = new(http: static _ => new HttpResponseMessage(HttpStatusCode.NoContent));

        GistMutationResult<bool> result = await harness.Service.DeleteAsync("token", "42", " x ");

        RecordedHttpRequest request = Assert.Single(harness.Http.Requests);
        Assert.Equal(HttpMethod.Delete, request.Method);
        Assert.Equal("https://api.github.com/gists/x", request.Uri.AbsoluteUri);
        Assert.Equal("Bearer token", request.Authorization);
        Assert.Equal(string.Empty, request.Body);
        Assert.Equal([new RecordedQueueRequest("42", "42:gist:delete-x", GitHubRequestPriority.Mutation)], harness.Queue.Requests);
        Assert.True(result.Value);
        Assert.Equal(GistMutationDurability.Durable, result.Durability);
        GistMutationJournalEntry saved = Assert.Single(harness.Journal.Entries("42"));
        Assert.Equal(GistMutationKind.Deleted, saved.Kind);
        Assert.Equal("x", saved.GistId);
        Assert.Empty(harness.Cache.Writes);
    }

    [Fact]
    public async Task Mutations_UseTheTrimmedAccount()
    {
        GistQueryServiceHarness harness = new(http: static _ => GistJson(Gist("new")));

        await harness.Service.CreateAsync("token", " 42 ", CreateRequest("created"));

        Assert.Equal([new RecordedQueueRequest("42", "42:gist:create", GitHubRequestPriority.Mutation)], harness.Queue.Requests);
        Assert.Single(harness.Journal.Entries("42"));
        Assert.Equal("42", Assert.Single(harness.Cache.Writes).UserId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Mutations_RejectInvalidRequestsWithoutSending(bool usePublicToken)
    {
        string token = usePublicToken ? GitHubAuthenticationConstants.PublicAccessToken : "token";
        GistQueryServiceHarness harness = new(http: static _ => GistJson(Gist("unused")));
        GitHubGistCreateRequest noFiles = new() { Description = "empty" };
        GitHubGistCreateRequest blankFile = new()
        {
            Files = new Dictionary<string, GitHubGistFileWriteRequest> { [" "] = new() { Content = "text" } }
        };
        GitHubGistUpdateRequest blankUpdate = new()
        {
            Files = new Dictionary<string, GitHubGistFileUpdateRequest?> { [" "] = new() { Content = "text" } }
        };

        await Assert.ThrowsAsync<ArgumentNullException>(() => harness.Service.CreateAsync(token, "42", null!));
        Assert.Equal("request", (await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Service.CreateAsync(token, "42", noFiles))).ParamName);
        Assert.Equal("request", (await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Service.CreateAsync(token, "42", blankFile))).ParamName);
        await Assert.ThrowsAsync<ArgumentNullException>(() => harness.Service.UpdateAsync(token, "42", " ", null!));
        Assert.Equal("gistId", (await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Service.UpdateAsync(token, "42", " ", blankUpdate))).ParamName);
        Assert.Equal("request", (await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Service.UpdateAsync(token, "42", "g", blankUpdate))).ParamName);
        Assert.Equal("gistId", (await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Service.DeleteAsync(token, "42", " "))).ParamName);

        Assert.Empty(harness.Http.Requests);
        Assert.Empty(harness.Queue.Requests);
        Assert.Empty(harness.Journal.Entries("42"));
    }

    [Fact]
    public async Task Mutation_GitHubErrorMessageIsReplacedWithAGeneralMessage()
    {
        GistQueryServiceHarness harness = new(http: static _ => Json(
            HttpStatusCode.UnprocessableEntity,
            "{\"message\":\"Validation failed\"}"));

        GitHubApiException exception = await Assert.ThrowsAsync<GitHubApiException>(
            () => harness.Service.CreateAsync("token", "42", CreateRequest("created")));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, exception.StatusCode);
        Assert.Equal(
            UserFacingError.ForInternalMessage("Validation failed", UserFacingErrorKind.Action, "gist-api"),
            exception.Message);
        Assert.Empty(harness.Journal.Entries("42"));
        Assert.Empty(harness.Cache.Writes);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"message\":\"  \"}")]
    [InlineData("null")]
    [InlineData("not json")]
    [InlineData("")]
    public async Task Mutation_ErrorWithoutAMessageNamesTheStatus(string body)
    {
        GistQueryServiceHarness harness = new(http: _ => Json(HttpStatusCode.UnprocessableEntity, body));

        GitHubApiException exception = await Assert.ThrowsAsync<GitHubApiException>(
            () => harness.Service.UpdateAsync("token", "42", "g", new GitHubGistUpdateRequest()));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, exception.StatusCode);
        Assert.Equal("GitHub returned HTTP 422.", exception.Message);
    }

    [Fact]
    public async Task Mutation_UnauthorizedRejectsTheToken()
    {
        GistQueryServiceHarness harness = new(http: static _ => Json(
            HttpStatusCode.Unauthorized,
            "{\"message\":\"Bad credentials\"}"));

        GitHubAuthenticationException exception = await Assert.ThrowsAsync<GitHubAuthenticationException>(
            () => harness.Service.DeleteAsync("token", "42", "g"));

        Assert.Equal(GitHubAuthenticationException.Fingerprint("token"), exception.RejectedTokenFingerprint);
        Assert.Equal(
            UserFacingError.ForInternalMessage("Bad credentials", UserFacingErrorKind.Action, "gist-api"),
            exception.Message);
        Assert.Empty(harness.Journal.Entries("42"));
    }

    [Fact]
    public async Task Mutation_CancellationWhileReadingTheErrorIsNotAnApiFailure()
    {
        GistQueryServiceHarness harness = new(http: static _ => new HttpResponseMessage(HttpStatusCode.InternalServerError)
        {
            Content = new ThrowingHttpContent(new OperationCanceledException())
        });

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => harness.Service.UpdateAsync("token", "42", "g", new GitHubGistUpdateRequest()));
    }

    [Fact]
    public async Task Mutation_UnreadableErrorNamesTheStatus()
    {
        GistQueryServiceHarness harness = new(http: static _ => new HttpResponseMessage(HttpStatusCode.InternalServerError)
        {
            Content = new ThrowingHttpContent(new IOException("The connection closed."))
        });

        GitHubApiException exception = await Assert.ThrowsAsync<GitHubApiException>(
            () => harness.Service.DeleteAsync("token", "42", "g"));

        Assert.Equal(HttpStatusCode.InternalServerError, exception.StatusCode);
        Assert.Equal("GitHub returned HTTP 500.", exception.Message);
    }

    [Fact]
    public async Task Mutation_EmptyResponseIsAnApiFailure()
    {
        GistQueryServiceHarness harness = new(http: static _ => Json(HttpStatusCode.OK, "null"));

        GitHubApiException exception = await Assert.ThrowsAsync<GitHubApiException>(
            () => harness.Service.CreateAsync("token", "42", CreateRequest("created")));

        Assert.Equal(HttpStatusCode.OK, exception.StatusCode);
        Assert.Equal("GitHub returned an empty gist response.", exception.Message);
        Assert.Empty(harness.Journal.Entries("42"));
    }

    [Fact]
    public async Task Mutation_NetworkFailureSavesNothing()
    {
        GistQueryServiceHarness harness = new(http: static _ => throw new HttpRequestException("Offline."));

        await Assert.ThrowsAsync<HttpRequestException>(
            () => harness.Service.UpdateAsync("token", "42", "g", new GitHubGistUpdateRequest()));
        await Assert.ThrowsAsync<HttpRequestException>(() => harness.Service.DeleteAsync("token", "42", "g"));

        Assert.Empty(harness.Journal.Entries("42"));
        Assert.Empty(harness.Cache.Writes);
        Assert.Empty(harness.Queries.Invalidations);
    }

    [Fact]
    public async Task Mutation_DetailCacheFailureStillReturnsADurableResult()
    {
        GistQueryServiceHarness harness = new(http: static _ => GistJson(Gist("g")));
        harness.Cache.FailWrite = static _ => new IOException("The disk is full.");

        GistMutationResult<GitHubGist> result = await harness.Service.UpdateAsync(
            "token",
            "42",
            "g",
            new GitHubGistUpdateRequest());

        Assert.Equal(GistMutationDurability.Durable, result.Durability);
        Assert.Single(harness.Journal.Entries("42"));
        Assert.Single(harness.Cache.Writes);
        Assert.Empty(harness.Queries.Invalidations);
    }

    [Theory]
    [InlineData("create")]
    [InlineData("update")]
    [InlineData("delete")]
    public async Task Mutation_JournalFailureClearsSavedCopiesAndSkipsTheDetailCache(string mutation)
    {
        GistQueryServiceHarness harness = new(http: static request => request.Method == HttpMethod.Delete
            ? new HttpResponseMessage(HttpStatusCode.NoContent)
            : GistJson(Gist("g")));
        harness.Journal.Fail = static operation => operation is "upsert" or "delete"
            ? new IOException("The journal is locked.")
            : null;

        GistMutationDurability durability = mutation switch
        {
            "create" => (await harness.Service.CreateAsync("token", "42", CreateRequest("created"))).Durability,
            "update" => (await harness.Service.UpdateAsync("token", "42", "g", new GitHubGistUpdateRequest())).Durability,
            _ => (await harness.Service.DeleteAsync("token", "42", "g")).Durability
        };

        Assert.Equal(GistMutationDurability.Degraded, durability);
        (string? userId, IReadOnlyList<string> tags) = Assert.Single(harness.Queries.Invalidations);
        Assert.Equal("42", userId);
        Assert.Equal(
            [GistCacheTagPolicy.List("42"), GistCacheTagPolicy.ListIndex("42"), GistCacheTagPolicy.Detail("42", "g")],
            tags);
        Assert.Empty(harness.Cache.Writes);
    }

    [Fact]
    public async Task Mutation_FailedCleanupAfterAJournalFailureStillReturns()
    {
        GistQueryServiceHarness harness = new(http: static _ => GistJson(Gist("g")));
        harness.Journal.Fail = static operation => operation == "upsert" ? new IOException("Locked.") : null;
        harness.Queries.InvalidationFailure = new IOException("The cache is locked too.");

        GistMutationResult<GitHubGist> result = await harness.Service.UpdateAsync(
            "token",
            "42",
            "g",
            new GitHubGistUpdateRequest());

        Assert.Equal(GistMutationDurability.Degraded, result.Durability);
        Assert.Equal("g", result.Value.Id);
        Assert.Single(harness.Queries.Invalidations);
    }
}
