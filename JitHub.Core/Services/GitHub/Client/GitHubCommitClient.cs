using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub;
using JitHub.Core.Models.GitHub.Commits;

namespace JitHub.Core.Services.GitHub.Client;

/// <summary>
/// Lists and reads commits and their comments, adds commit comments,
/// compares commits, and lists check runs.
/// </summary>
internal sealed class GitHubCommitClient
{
    private readonly GitHubApiConnection _connection;

    public GitHubCommitClient(GitHubApiConnection connection)
    {
        _connection = connection;
    }

    public async Task<IReadOnlyList<GitHubCommit>> GetCommitsAsync(
        string token,
        string owner,
        string name,
        string? gitRef,
        int pageSize,
        int pageNumber = 1,
        CancellationToken cancellationToken = default)
    {
        string query = $"per_page={pageSize}&page={pageNumber}";
        if (!string.IsNullOrWhiteSpace(gitRef))
        {
            query = $"{query}&sha={Uri.EscapeDataString(gitRef)}";
        }

        string path = $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/commits?{query}";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        GitHubCommit[] commits = await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubCommitArray,
            "commit list",
            cancellationToken);
        return commits;
    }

    public async Task<GitHubCommit> GetCommitAsync(
        string token,
        string owner,
        string name,
        string gitRef,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/commits/{Uri.EscapeDataString(gitRef)}";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        return await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubCommit,
            "commit",
            cancellationToken);
    }

    public async Task<IReadOnlyList<GitHubCommitComment>> GetCommitCommentsAsync(
        string token,
        string owner,
        string name,
        string gitRef,
        int pageSize = 100,
        int pageNumber = 1,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/commits/{Uri.EscapeDataString(gitRef)}/comments?per_page={pageSize}&page={pageNumber}";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        GitHubCommitComment[] comments = await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubCommitCommentArray,
            "commit comment list",
            cancellationToken);
        return comments;
    }

    public async Task<GitHubCommitComment> CreateCommitCommentAsync(
        string token,
        string owner,
        string name,
        string gitRef,
        string body,
        string? path = null,
        int? position = null,
        CancellationToken cancellationToken = default)
    {
        string requestPath =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/commits/{Uri.EscapeDataString(gitRef)}/comments";
        GitHubCommitCommentCreateRequest payload = new()
        {
            Body = GitHubApiRequests.NormalizeLineEndings(body) ?? string.Empty,
            Path = string.IsNullOrWhiteSpace(path) ? null : path,
            Position = position
        };
        using HttpRequestMessage request = GitHubApiRequests.CreateJsonRequest(
            HttpMethod.Post,
            requestPath,
            token,
            payload,
            GitHubJsonSerializerContext.Default.GitHubCommitCommentCreateRequest);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        return await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubCommitComment,
            "commit comment",
            cancellationToken);
    }

    public async Task<GitHubCompareResult> CompareCommitsAsync(
        string token,
        string owner,
        string name,
        string @base,
        string head,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/compare/{Uri.EscapeDataString(@base)}...{Uri.EscapeDataString(head)}";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        return await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubCompareResult,
            "compare result",
            cancellationToken);
    }

    public async Task<IReadOnlyList<GitHubCheckRun>> GetCheckRunsAsync(
        string token,
        string owner,
        string name,
        string gitRef,
        int pageSize = 100,
        int pageNumber = 1,
        string? checkName = null,
        string? status = null,
        string? filter = null,
        CancellationToken cancellationToken = default)
    {
        List<string> queryParts =
        [
            $"per_page={pageSize}",
            $"page={pageNumber}"
        ];
        GitHubApiRequests.AddOptionalQueryParameter(queryParts, "check_name", checkName);
        GitHubApiRequests.AddOptionalQueryParameter(queryParts, "status", status);
        GitHubApiRequests.AddOptionalQueryParameter(queryParts, "filter", filter);

        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/commits/{Uri.EscapeDataString(gitRef)}/check-runs?{string.Join("&", queryParts)}";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        GitHubCheckRunResponse result = await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubCheckRunResponse,
            "check run list",
            cancellationToken);
        return result.CheckRuns;
    }
}
