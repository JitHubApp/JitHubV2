using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub;
using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.Services.Authentication;
using JitHub.Core.Services.GitHub.Transport;

namespace JitHub.Core.Services.GitHub.Client;

/// <summary>
/// Reads, creates, forks and deletes repositories, lists the signed-in user's
/// repositories, watches and unwatches them, and searches for them.
/// </summary>
internal sealed class GitHubRepositoryClient
{
    private readonly GitHubApiConnection _connection;

    public GitHubRepositoryClient(GitHubApiConnection connection)
    {
        _connection = connection;
    }

    public async Task<GitHubRepository> GetRepositoryAsync(
        string token,
        string owner,
        string name,
        CancellationToken cancellationToken = default)
    {
        string path = $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        return await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubRepository,
            "repository",
            cancellationToken);
    }

    public async Task<GitHubRepository> GetRepositoryAsync(
        string token,
        long repositoryId,
        CancellationToken cancellationToken = default)
    {
        string path = $"repositories/{repositoryId}";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        return await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubRepository,
            "repository",
            cancellationToken);
    }

    public async Task<GitHubRepository> CreateRepositoryAsync(
        string token,
        GitHubRepositoryCreateOptions options,
        CancellationToken cancellationToken = default)
    {
        GitHubRepositoryCreateRequest payload = new()
        {
            Name = options.Name,
            Description = string.IsNullOrWhiteSpace(options.Description) ? null : options.Description,
            Homepage = string.IsNullOrWhiteSpace(options.Homepage) ? null : options.Homepage,
            Private = options.Private,
            Visibility = string.IsNullOrWhiteSpace(options.Visibility) ? null : options.Visibility,
            AutoInit = options.AutoInit,
            LicenseTemplate = string.IsNullOrWhiteSpace(options.LicenseTemplate) ? null : options.LicenseTemplate,
            GitignoreTemplate = string.IsNullOrWhiteSpace(options.GitignoreTemplate) ? null : options.GitignoreTemplate,
            HasIssues = options.HasIssues,
            HasProjects = options.HasProjects,
            HasWiki = options.HasWiki
        };
        using HttpRequestMessage request = GitHubApiRequests.CreateJsonRequest(
            HttpMethod.Post,
            "user/repos",
            token,
            payload,
            GitHubJsonSerializerContext.Default.GitHubRepositoryCreateRequest);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        return await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubRepository,
            "repository",
            cancellationToken);
    }

    public async Task<bool> IsRepositoryWatchedAsync(
        string token,
        string owner,
        string name,
        CancellationToken cancellationToken = default)
    {
        string path = $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/subscription";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return false;
        }

        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);
        GitHubRepositorySubscription subscription = await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubRepositorySubscription,
            "repository subscription",
            cancellationToken);
        return subscription.Subscribed && !subscription.Ignored;
    }

    public async Task WatchRepositoryAsync(
        string token,
        string owner,
        string name,
        CancellationToken cancellationToken = default)
    {
        string path = $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/subscription";
        GitHubRepositorySubscriptionRequest payload = new()
        {
            Subscribed = true,
            Ignored = false
        };
        using HttpRequestMessage request = GitHubApiRequests.CreateJsonRequest(
            HttpMethod.Put,
            path,
            token,
            payload,
            GitHubJsonSerializerContext.Default.GitHubRepositorySubscriptionRequest);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);
    }

    public async Task UnwatchRepositoryAsync(
        string token,
        string owner,
        string name,
        CancellationToken cancellationToken = default)
    {
        string path = $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/subscription";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Delete, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return;
        }

        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);
    }

    public async Task<GitHubRepository> ForkRepositoryAsync(
        string token,
        string owner,
        string name,
        CancellationToken cancellationToken = default)
    {
        string path = $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/forks";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Post, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        return await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubRepository,
            "repository",
            cancellationToken);
    }

    public async Task DeleteRepositoryAsync(
        string token,
        string owner,
        string name,
        CancellationToken cancellationToken = default)
    {
        string path = $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Delete, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);
    }

    public async Task<IReadOnlyList<GitHubRepository>> GetRepositoriesForCurrentUserAsync(
        string token,
        int pageSize,
        int pageNumber = 1,
        CancellationToken cancellationToken = default)
    {
        string path = GitHubAuthenticationConstants.IsPublicAccessToken(token)
            ? $"users/JitHubApp/repos?sort=updated&direction=desc&per_page={pageSize}&page={pageNumber}"
            : $"user/repos?sort=updated&direction=desc&per_page={pageSize}&page={pageNumber}";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        GitHubRepository[] repositories = await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubRepositoryArray,
            "repository list",
            cancellationToken);
        return repositories;
    }

    public async Task<IReadOnlyList<GitHubRepository>> SearchRepositoriesAsync(
        string token,
        string query,
        int pageSize,
        int pageNumber = 1,
        CancellationToken cancellationToken = default)
    {
        GitHubRepository? exactMatch = null;
        if (TryParseRepositoryFullName(query, out string owner, out string name))
        {
            try
            {
                exactMatch = await GetRepositoryAsync(token, owner, name, cancellationToken);
            }
            catch (GitHubApiException)
            {
                exactMatch = null;
            }
            catch (HttpRequestException)
            {
                exactMatch = null;
            }
        }

        string path =
            $"search/repositories?q={Uri.EscapeDataString(query)}&per_page={pageSize}&page={pageNumber}";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        GitHubRepositorySearchResponse searchResponse = await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubRepositorySearchResponse,
            "repository search",
            cancellationToken);
        if (exactMatch is null)
        {
            return searchResponse.Items;
        }

        return searchResponse.Items
            .Prepend(exactMatch)
            .GroupBy(repository => repository.Id)
            .Select(group => group.First())
            .Take(pageSize)
            .ToList();
    }

    private static bool TryParseRepositoryFullName(string query, out string owner, out string name)
    {
        owner = string.Empty;
        name = string.Empty;

        if (string.IsNullOrWhiteSpace(query))
        {
            return false;
        }

        string trimmed = query.Trim();
        if (trimmed.Contains(' ', StringComparison.Ordinal))
        {
            return false;
        }

        string[] parts = trimmed.Split('/', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2)
        {
            return false;
        }

        owner = parts[0];
        name = parts[1];
        return owner.Length > 0 && name.Length > 0;
    }
}
