using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub;

namespace JitHub.Core.Services.GitHub.Client;

/// <summary>
/// Lists, adds and removes reactions on issues, issue comments and pull
/// request review comments.
/// </summary>
internal sealed class GitHubReactionClient
{
    private readonly GitHubApiConnection _connection;

    public GitHubReactionClient(GitHubApiConnection connection)
    {
        _connection = connection;
    }

    public async Task<IReadOnlyList<GitHubReaction>> GetIssueReactionsAsync(
        string token,
        string owner,
        string name,
        int issueNumber,
        int pageSize = 100,
        int pageNumber = 1,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/issues/{issueNumber}/reactions?per_page={pageSize}&page={pageNumber}";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        GitHubReaction[] reactions = await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubReactionArray,
            "issue reaction list",
            cancellationToken);
        return reactions;
    }

    public async Task<IReadOnlyList<GitHubReaction>> GetIssueCommentReactionsAsync(
        string token,
        string owner,
        string name,
        long commentId,
        int pageSize = 100,
        int pageNumber = 1,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/issues/comments/{commentId}/reactions?per_page={pageSize}&page={pageNumber}";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        GitHubReaction[] reactions = await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubReactionArray,
            "issue comment reaction list",
            cancellationToken);
        return reactions;
    }

    public async Task ReactToIssueAsync(
        string token,
        string owner,
        string name,
        int issueNumber,
        string reactionContent,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/issues/{issueNumber}/reactions";
        GitHubReactionCreateRequest payload = new()
        {
            Content = reactionContent
        };
        using HttpRequestMessage request = GitHubApiRequests.CreateJsonRequest(
            HttpMethod.Post,
            path,
            token,
            payload,
            GitHubJsonSerializerContext.Default.GitHubReactionCreateRequest);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);
    }

    public async Task ReactToIssueCommentAsync(
        string token,
        string owner,
        string name,
        long commentId,
        string reactionContent,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/issues/comments/{commentId}/reactions";
        GitHubReactionCreateRequest payload = new()
        {
            Content = reactionContent
        };
        using HttpRequestMessage request = GitHubApiRequests.CreateJsonRequest(
            HttpMethod.Post,
            path,
            token,
            payload,
            GitHubJsonSerializerContext.Default.GitHubReactionCreateRequest);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);
    }

    public async Task DeleteIssueReactionAsync(
        string token,
        string owner,
        string name,
        int issueNumber,
        long reactionId,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/issues/{issueNumber}/reactions/{reactionId}";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Delete, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);
    }

    public async Task DeleteIssueCommentReactionAsync(
        string token,
        string owner,
        string name,
        long commentId,
        long reactionId,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/issues/comments/{commentId}/reactions/{reactionId}";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Delete, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);
    }

    public async Task<IReadOnlyList<GitHubReaction>> GetPullRequestReviewCommentReactionsAsync(
        string token,
        string owner,
        string name,
        long commentId,
        int pageSize = 100,
        int pageNumber = 1,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/pulls/comments/{commentId}/reactions?per_page={pageSize}&page={pageNumber}";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        GitHubReaction[] reactions = await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubReactionArray,
            "pull request review comment reaction list",
            cancellationToken);
        return reactions;
    }

    public async Task ReactToPullRequestReviewCommentAsync(
        string token,
        string owner,
        string name,
        long commentId,
        string reactionContent,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/pulls/comments/{commentId}/reactions";
        GitHubReactionCreateRequest payload = new()
        {
            Content = reactionContent
        };
        using HttpRequestMessage request = GitHubApiRequests.CreateJsonRequest(
            HttpMethod.Post,
            path,
            token,
            payload,
            GitHubJsonSerializerContext.Default.GitHubReactionCreateRequest);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);
    }

    public async Task DeletePullRequestReviewCommentReactionAsync(
        string token,
        string owner,
        string name,
        long commentId,
        long reactionId,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/pulls/comments/{commentId}/reactions/{reactionId}";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Delete, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);
    }
}
