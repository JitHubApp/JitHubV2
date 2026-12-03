using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub;
using JitHub.Core.Models.GitHub.Commits;
using JitHub.Core.Models.GitHub.PullRequests;

namespace JitHub.Core.Services.GitHub.Client;

/// <summary>
/// Lists, reads, creates, updates and merges pull requests, lists their
/// commits, and adds or removes requested reviewers.
/// </summary>
internal sealed class GitHubPullRequestClient
{
    private readonly GitHubApiConnection _connection;

    public GitHubPullRequestClient(GitHubApiConnection connection)
    {
        _connection = connection;
    }

    public async Task<IReadOnlyList<GitHubPullRequest>> GetPullRequestsAsync(
        string token,
        string owner,
        string name,
        int pageSize,
        int pageNumber = 1,
        GitHubPullRequestQueryOptions? queryOptions = null,
        CancellationToken cancellationToken = default)
    {
        GitHubPullRequestQueryOptions query = queryOptions ?? new GitHubPullRequestQueryOptions();
        List<string> queryParts =
        [
            $"state={Uri.EscapeDataString(query.State)}",
            $"sort={Uri.EscapeDataString(query.Sort)}",
            $"direction={Uri.EscapeDataString(query.Direction)}",
            $"per_page={pageSize}",
            $"page={pageNumber}"
        ];

        GitHubApiRequests.AddOptionalQueryParameter(queryParts, "head", query.Head);
        GitHubApiRequests.AddOptionalQueryParameter(queryParts, "base", query.Base);

        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/pulls?{string.Join("&", queryParts)}";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        GitHubPullRequest[] pullRequests = await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubPullRequestArray,
            "pull request list",
            cancellationToken);
        return pullRequests;
    }

    public async Task<GitHubPullRequest> GetPullRequestAsync(
        string token,
        string owner,
        string name,
        int pullRequestNumber,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/pulls/{pullRequestNumber}";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        return await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubPullRequest,
            "pull request",
            cancellationToken);
    }

    public async Task<IReadOnlyList<GitHubCommit>> GetPullRequestCommitsAsync(
        string token,
        string owner,
        string name,
        int pullRequestNumber,
        int pageSize = 100,
        int pageNumber = 1,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/pulls/{pullRequestNumber}/commits?per_page={pageSize}&page={pageNumber}";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        GitHubCommit[] commits = await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubCommitArray,
            "pull request commit list",
            cancellationToken);
        return commits;
    }

    public async Task<GitHubPullRequest> CreatePullRequestAsync(
        string token,
        string owner,
        string name,
        string title,
        string head,
        string @base,
        string? body,
        CancellationToken cancellationToken = default)
    {
        string path = $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/pulls";
        GitHubPullRequestCreateRequest payload = new()
        {
            Title = title,
            Head = head,
            Base = @base,
            Body = GitHubApiRequests.NormalizeLineEndings(body)
        };
        using HttpRequestMessage request = GitHubApiRequests.CreateJsonRequest(
            HttpMethod.Post,
            path,
            token,
            payload,
            GitHubJsonSerializerContext.Default.GitHubPullRequestCreateRequest);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        return await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubPullRequest,
            "pull request",
            cancellationToken);
    }

    public async Task<GitHubPullRequest> UpdatePullRequestAsync(
        string token,
        string owner,
        string name,
        int pullRequestNumber,
        string? title,
        string? body,
        string? state = null,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/pulls/{pullRequestNumber}";
        GitHubPullRequestUpdateRequest payload = new()
        {
            Title = title,
            Body = GitHubApiRequests.NormalizeLineEndings(body),
            State = state
        };
        using HttpRequestMessage request = GitHubApiRequests.CreateJsonRequest(
            HttpMethod.Patch,
            path,
            token,
            payload,
            GitHubJsonSerializerContext.Default.GitHubPullRequestUpdateRequest);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        return await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubPullRequest,
            "pull request",
            cancellationToken);
    }

    public async Task AddPullRequestReviewersAsync(
        string token,
        string owner,
        string name,
        int pullRequestNumber,
        IReadOnlyList<string> reviewers,
        CancellationToken cancellationToken = default)
    {
        if (reviewers.Count == 0)
        {
            return;
        }

        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/pulls/{pullRequestNumber}/requested_reviewers";
        GitHubPullRequestReviewersUpdateRequest payload = new()
        {
            Reviewers = reviewers
        };
        using HttpRequestMessage request = GitHubApiRequests.CreateJsonRequest(
            HttpMethod.Post,
            path,
            token,
            payload,
            GitHubJsonSerializerContext.Default.GitHubPullRequestReviewersUpdateRequest);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);
    }

    public async Task RemovePullRequestReviewersAsync(
        string token,
        string owner,
        string name,
        int pullRequestNumber,
        IReadOnlyList<string> reviewers,
        CancellationToken cancellationToken = default)
    {
        if (reviewers.Count == 0)
        {
            return;
        }

        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/pulls/{pullRequestNumber}/requested_reviewers";
        GitHubPullRequestReviewersUpdateRequest payload = new()
        {
            Reviewers = reviewers
        };
        using HttpRequestMessage request = GitHubApiRequests.CreateJsonRequest(
            HttpMethod.Delete,
            path,
            token,
            payload,
            GitHubJsonSerializerContext.Default.GitHubPullRequestReviewersUpdateRequest);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);
    }

    public async Task<GitHubPullRequestMergeResult> MergePullRequestAsync(
        string token,
        string owner,
        string name,
        int pullRequestNumber,
        string mergeMethod,
        string? commitTitle,
        string? commitMessage,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/pulls/{pullRequestNumber}/merge";
        GitHubPullRequestMergeRequest payload = new()
        {
            MergeMethod = mergeMethod,
            CommitTitle = string.IsNullOrWhiteSpace(commitTitle) ? null : commitTitle,
            CommitMessage = GitHubApiRequests.NormalizeLineEndings(commitMessage)
        };
        using HttpRequestMessage request = GitHubApiRequests.CreateJsonRequest(
            HttpMethod.Put,
            path,
            token,
            payload,
            GitHubJsonSerializerContext.Default.GitHubPullRequestMergeRequest);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        return await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubPullRequestMergeResult,
            "pull request merge result",
            cancellationToken);
    }
}
