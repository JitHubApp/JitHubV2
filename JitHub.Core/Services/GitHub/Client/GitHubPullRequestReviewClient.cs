using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub;
using JitHub.Core.Models.GitHub.PullRequests;
using JitHub.Core.Services.PullRequests;

namespace JitHub.Core.Services.GitHub.Client;

/// <summary>
/// Lists and submits pull request reviews, and lists, replies to, edits and
/// deletes review comments.
/// </summary>
internal sealed class GitHubPullRequestReviewClient
{
    private readonly GitHubApiConnection _connection;

    public GitHubPullRequestReviewClient(GitHubApiConnection connection)
    {
        _connection = connection;
    }

    public async Task<IReadOnlyList<GitHubPullRequestReview>> GetPullRequestReviewsAsync(
        string token,
        string owner,
        string name,
        int pullRequestNumber,
        int pageSize = 100,
        int pageNumber = 1,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/pulls/{pullRequestNumber}/reviews?per_page={pageSize}&page={pageNumber}";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        GitHubPullRequestReview[] reviews = await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubPullRequestReviewArray,
            "pull request review list",
            cancellationToken);
        return reviews;
    }

    public async Task<IReadOnlyList<GitHubPullRequestReviewComment>> GetPullRequestReviewCommentsAsync(
        string token,
        string owner,
        string name,
        int pullRequestNumber,
        int pageSize = 100,
        int pageNumber = 1,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/pulls/{pullRequestNumber}/comments?per_page={pageSize}&page={pageNumber}";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        GitHubPullRequestReviewComment[] comments = await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubPullRequestReviewCommentArray,
            "pull request review comment list",
            cancellationToken);
        return comments;
    }

    public async Task<GitHubPullRequestReviewComment> ReplyToPullRequestReviewCommentAsync(
        string token,
        string owner,
        string name,
        int pullRequestNumber,
        long commentId,
        string body,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/pulls/{pullRequestNumber}/comments/{commentId}/replies";
        GitHubIssueCommentCreateRequest payload = new()
        {
            Body = GitHubApiRequests.NormalizeLineEndings(body) ?? string.Empty
        };
        using HttpRequestMessage request = GitHubApiRequests.CreateJsonRequest(
            HttpMethod.Post,
            path,
            token,
            payload,
            GitHubJsonSerializerContext.Default.GitHubIssueCommentCreateRequest);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        return await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubPullRequestReviewComment,
            "pull request review comment",
            cancellationToken);
    }

    public async Task<GitHubPullRequestReviewComment> UpdatePullRequestReviewCommentAsync(
        string token,
        string owner,
        string name,
        long commentId,
        string body,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/pulls/comments/{commentId}";
        GitHubIssueCommentUpdateRequest payload = new()
        {
            Body = GitHubApiRequests.NormalizeLineEndings(body) ?? string.Empty
        };
        using HttpRequestMessage request = GitHubApiRequests.CreateJsonRequest(
            HttpMethod.Patch,
            path,
            token,
            payload,
            GitHubJsonSerializerContext.Default.GitHubIssueCommentUpdateRequest);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        return await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubPullRequestReviewComment,
            "pull request review comment",
            cancellationToken);
    }

    public async Task DeletePullRequestReviewCommentAsync(
        string token,
        string owner,
        string name,
        long commentId,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/pulls/comments/{commentId}";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Delete, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);
    }

    public async Task<GitHubPullRequestReview> CreatePullRequestReviewAsync(
        string token,
        string owner,
        string name,
        int pullRequestNumber,
        PullRequestReviewSubmission submission,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(submission);
        PullRequestReviewSubmissionPolicy.Validate(submission);

        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/pulls/{pullRequestNumber}/reviews";
        GitHubPullRequestReviewCreateRequest payload = new()
        {
            Body = GitHubApiRequests.NormalizeLineEndings(submission.Body),
            Event = PullRequestReviewSubmissionPolicy.ToApiEvent(submission.Decision)
        };
        using HttpRequestMessage request = GitHubApiRequests.CreateJsonRequest(
            HttpMethod.Post,
            path,
            token,
            payload,
            GitHubJsonSerializerContext.Default.GitHubPullRequestReviewCreateRequest);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        return await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubPullRequestReview,
            "pull request review",
            cancellationToken);
    }
}
