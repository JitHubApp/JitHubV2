using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub;
using JitHub.Core.Models.GitHub.Issues;
using JitHub.Core.Services.Profile;

namespace JitHub.Core.Services.GitHub.Client;

/// <summary>
/// Lists, creates, edits, deletes, pins and unpins issue comments, and hides
/// or shows any comment.
/// </summary>
internal sealed class GitHubCommentClient
{
    private readonly GitHubApiConnection _connection;

    public GitHubCommentClient(GitHubApiConnection connection)
    {
        _connection = connection;
    }

    public async Task<IReadOnlyList<GitHubIssueComment>> GetIssueCommentsAsync(
        string token,
        string owner,
        string name,
        int issueNumber,
        int pageSize = 100,
        int pageNumber = 1,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/issues/{issueNumber}/comments?sort=created&direction=asc&per_page={pageSize}&page={pageNumber}";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, path, token);
        GitHubApiRequests.SetApiVersion(request, GitHubApiRequests.CommentApiVersion);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        GitHubIssueComment[] comments = await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubIssueCommentArray,
            "issue comment list",
            cancellationToken);
        return comments;
    }

    public async Task<GitHubIssueComment> CreateIssueCommentAsync(
        string token,
        string owner,
        string name,
        int issueNumber,
        string body,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/issues/{issueNumber}/comments";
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
            GitHubJsonSerializerContext.Default.GitHubIssueComment,
            "issue comment",
            cancellationToken);
    }

    public async Task<GitHubIssueComment> UpdateIssueCommentAsync(
        string token,
        string owner,
        string name,
        long commentId,
        string body,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/issues/comments/{commentId}";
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
        GitHubApiRequests.SetApiVersion(request, GitHubApiRequests.CommentApiVersion);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        return await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubIssueComment,
            "issue comment",
            cancellationToken);
    }

    public async Task DeleteIssueCommentAsync(
        string token,
        string owner,
        string name,
        long commentId,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/issues/comments/{commentId}";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Delete, path, token);
        GitHubApiRequests.SetApiVersion(request, GitHubApiRequests.CommentApiVersion);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);
    }

    public async Task<GitHubIssueComment> PinIssueCommentAsync(
        string token,
        string owner,
        string name,
        long commentId,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/issues/comments/{commentId}/pin";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Put, path, token);
        GitHubApiRequests.SetApiVersion(request, GitHubApiRequests.CommentApiVersion);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        return await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubIssueComment,
            "pinned issue comment",
            cancellationToken);
    }

    public async Task UnpinIssueCommentAsync(
        string token,
        string owner,
        string name,
        long commentId,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/issues/comments/{commentId}/pin";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Delete, path, token);
        GitHubApiRequests.SetApiVersion(request, GitHubApiRequests.CommentApiVersion);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);
    }

    public async Task MinimizeCommentAsync(
        string token,
        string nodeId,
        string classifier,
        CancellationToken cancellationToken = default)
    {
        const string query = "mutation($subjectId: ID!, $classifier: ReportedContentClassifiers!) { minimizeComment(input: { subjectId: $subjectId, classifier: $classifier }) { minimizedComment { isMinimized minimizedReason } } }";
        GitHubGraphQlTransport transport = _connection.CreateGraphQlTransport();
        await transport.SendAsync<GitHubCommentMutationData>(
            token,
            new GitHubGraphQlRequest
            {
                Query = query,
                Variables = new Dictionary<string, string?>
                {
                    ["subjectId"] = nodeId,
                    ["classifier"] = classifier
                }
            },
            GitHubJsonSerializerContext.Default.GitHubCommentMutationGraphQlResponse,
            cancellationToken);
    }

    public async Task UnminimizeCommentAsync(
        string token,
        string nodeId,
        CancellationToken cancellationToken = default)
    {
        const string query = "mutation($subjectId: ID!) { unminimizeComment(input: { subjectId: $subjectId }) { unminimizedComment { isMinimized minimizedReason } } }";
        GitHubGraphQlTransport transport = _connection.CreateGraphQlTransport();
        await transport.SendAsync<GitHubCommentMutationData>(
            token,
            new GitHubGraphQlRequest
            {
                Query = query,
                Variables = new Dictionary<string, string?>
                {
                    ["subjectId"] = nodeId
                }
            },
            GitHubJsonSerializerContext.Default.GitHubCommentMutationGraphQlResponse,
            cancellationToken);
    }
}
