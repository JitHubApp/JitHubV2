using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub;
using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.Models.GitHub.Users;

namespace JitHub.Core.Services.GitHub.Client;

/// <summary>
/// Stars and unstars repositories, and lists stargazers and starred repositories.
/// </summary>
internal sealed class GitHubStarClient
{
    private readonly GitHubApiConnection _connection;

    public GitHubStarClient(GitHubApiConnection connection)
    {
        _connection = connection;
    }

    public async Task<bool> IsRepositoryStarredAsync(
        string token,
        string owner,
        string name,
        CancellationToken cancellationToken = default)
    {
        string path = $"user/starred/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NoContent)
        {
            return true;
        }

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return false;
        }

        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);
        return true;
    }

    public async Task StarRepositoryAsync(
        string token,
        string owner,
        string name,
        CancellationToken cancellationToken = default)
    {
        string path = $"user/starred/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Put, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);
    }

    public async Task UnstarRepositoryAsync(
        string token,
        string owner,
        string name,
        CancellationToken cancellationToken = default)
    {
        string path = $"user/starred/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Delete, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return;
        }

        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);
    }

    public async Task<IReadOnlyList<GitHubActor>> GetStargazersAsync(
        string token,
        string owner,
        string name,
        int pageSize = 100,
        int pageNumber = 1,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/stargazers?per_page={pageSize}&page={pageNumber}";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        GitHubActor[] stargazers = await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubActorArray,
            "stargazer list",
            cancellationToken);
        return stargazers;
    }

    public async Task<IReadOnlyList<GitHubRepository>> GetStarredRepositoriesForUserAsync(
        string token,
        string userName,
        int pageSize = 100,
        int pageNumber = 1,
        string? sort = null,
        string? direction = null,
        CancellationToken cancellationToken = default)
    {
        string path = BuildStarredRepositoriesPath(
            $"users/{Uri.EscapeDataString(userName)}/starred",
            pageSize,
            pageNumber,
            sort,
            direction);
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        GitHubRepository[] repositories = await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubRepositoryArray,
            "starred repository list",
            cancellationToken);
        return repositories;
    }

    public async Task<IReadOnlyList<GitHubRepository>> GetStarredRepositoriesForCurrentUserAsync(
        string token,
        int pageSize = 100,
        int pageNumber = 1,
        string? sort = null,
        string? direction = null,
        CancellationToken cancellationToken = default)
    {
        string path = BuildStarredRepositoriesPath("user/starred", pageSize, pageNumber, sort, direction);
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        GitHubRepository[] repositories = await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubRepositoryArray,
            "starred repository list",
            cancellationToken);
        return repositories;
    }

    private static string BuildStarredRepositoriesPath(
        string basePath,
        int pageSize,
        int pageNumber,
        string? sort,
        string? direction)
    {
        List<string> queryParts =
        [
            $"per_page={pageSize}",
            $"page={pageNumber}"
        ];
        GitHubApiRequests.AddOptionalQueryParameter(queryParts, "sort", sort);
        GitHubApiRequests.AddOptionalQueryParameter(queryParts, "direction", direction);
        return $"{basePath}?{string.Join("&", queryParts)}";
    }
}
