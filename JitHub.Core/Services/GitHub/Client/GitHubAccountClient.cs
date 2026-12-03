using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub;
using JitHub.Core.Models.GitHub.Activities;
using JitHub.Core.Models.GitHub.Users;

namespace JitHub.Core.Services.GitHub.Client;

/// <summary>
/// Reads the signed-in user, the scopes of their token, and a user's activity events.
/// </summary>
internal sealed class GitHubAccountClient
{
    private readonly GitHubApiConnection _connection;

    public GitHubAccountClient(GitHubApiConnection connection)
    {
        _connection = connection;
    }

    public async Task<IReadOnlySet<string>> GetTokenScopesAsync(
        string token,
        CancellationToken cancellationToken = default)
    {
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, "user", token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        if (!response.Headers.TryGetValues("X-OAuth-Scopes", out IEnumerable<string>? headerValues))
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }

        return headerValues
            .SelectMany(value => value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Where(scope => !string.IsNullOrWhiteSpace(scope))
            .ToHashSet(StringComparer.Ordinal);
    }

    public async Task<GitHubUser> GetCurrentUserAsync(string token, CancellationToken cancellationToken = default)
    {
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, "user", token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);
        return await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubUser,
            "user",
            cancellationToken);
    }

    public async Task<IReadOnlyList<GitHubActivityEvent>> GetUserEventsAsync(
        string token,
        string userName,
        int pageSize,
        int pageNumber = 1,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"users/{Uri.EscapeDataString(userName)}/events?per_page={pageSize}&page={pageNumber}";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        GitHubActivityEvent[] events = await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubActivityEventArray,
            "user event list",
            cancellationToken);
        return events;
    }

    public async Task<IReadOnlyList<GitHubActivityEvent>> GetReceivedEventsAsync(
        string token,
        string userName,
        int pageSize,
        int pageNumber = 1,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"users/{Uri.EscapeDataString(userName)}/received_events?per_page={pageSize}&page={pageNumber}";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        GitHubActivityEvent[] events = await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubActivityEventArray,
            "received event list",
            cancellationToken);
        return events;
    }
}
