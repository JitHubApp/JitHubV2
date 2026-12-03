using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub;
using JitHub.Core.Models.GitHub.Issues;

namespace JitHub.Core.Services.GitHub.Client;

/// <summary>
/// Lists, reads, creates and updates issues, and lists an issue's events.
/// </summary>
internal sealed class GitHubIssueClient
{
    private readonly GitHubApiConnection _connection;

    public GitHubIssueClient(GitHubApiConnection connection)
    {
        _connection = connection;
    }

    public async Task<IReadOnlyList<GitHubIssue>> GetIssuesAsync(
        string token,
        string owner,
        string name,
        int pageSize,
        int pageNumber = 1,
        GitHubIssueQueryOptions? queryOptions = null,
        bool includePullRequests = false,
        CancellationToken cancellationToken = default)
    {
        GitHubIssueQueryOptions query = queryOptions ?? new GitHubIssueQueryOptions();
        List<string> queryParts =
        [
            $"state={Uri.EscapeDataString(query.State)}",
            $"sort={Uri.EscapeDataString(query.Sort)}",
            $"direction={Uri.EscapeDataString(query.Direction)}",
            $"per_page={pageSize}",
            $"page={pageNumber}"
        ];

        GitHubApiRequests.AddOptionalQueryParameter(queryParts, "since", query.Since?.UtcDateTime.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        GitHubApiRequests.AddOptionalQueryParameter(queryParts, "labels", query.Labels);
        GitHubApiRequests.AddOptionalQueryParameter(queryParts, "milestone", query.Milestone);
        GitHubApiRequests.AddOptionalQueryParameter(queryParts, "assignee", query.Assignee);
        GitHubApiRequests.AddOptionalQueryParameter(queryParts, "creator", query.Creator);
        GitHubApiRequests.AddOptionalQueryParameter(queryParts, "mentioned", query.Mentioned);
        GitHubApiRequests.AddOptionalQueryParameter(queryParts, "filter", query.Filter);

        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/issues?{string.Join("&", queryParts)}";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        GitHubIssue[] issues = await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubIssueArray,
            "issue list",
            cancellationToken);
        return includePullRequests
            ? issues
            : issues.Where(static issue => !issue.IsPullRequest).ToArray();
    }

    public async Task<IReadOnlyList<GitHubIssue>> GetCurrentUserIssuesAsync(
        string token,
        int pageSize,
        int pageNumber = 1,
        GitHubIssueQueryOptions? queryOptions = null,
        CancellationToken cancellationToken = default)
    {
        GitHubIssueQueryOptions query = queryOptions ?? new GitHubIssueQueryOptions();
        List<string> queryParts =
        [
            $"state={Uri.EscapeDataString(query.State)}",
            $"sort={Uri.EscapeDataString(query.Sort)}",
            $"direction={Uri.EscapeDataString(query.Direction)}",
            $"per_page={pageSize}",
            $"page={pageNumber}"
        ];

        GitHubApiRequests.AddOptionalQueryParameter(queryParts, "since", query.Since?.UtcDateTime.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        GitHubApiRequests.AddOptionalQueryParameter(queryParts, "labels", query.Labels);
        GitHubApiRequests.AddOptionalQueryParameter(queryParts, "filter", query.Filter);

        string path = $"issues?{string.Join("&", queryParts)}";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        GitHubIssue[] issues = await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubIssueArray,
            "current user issue list",
            cancellationToken);
        return issues.Where(static issue => !issue.IsPullRequest).ToArray();
    }

    public async Task<GitHubIssue> GetIssueAsync(
        string token,
        string owner,
        string name,
        int issueNumber,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/issues/{issueNumber}";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        return await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubIssue,
            "issue",
            cancellationToken);
    }

    public async Task<IReadOnlyList<GitHubIssueEvent>> GetIssueEventsAsync(
        string token,
        string owner,
        string name,
        int issueNumber,
        int pageSize = 100,
        int pageNumber = 1,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/issues/{issueNumber}/events?per_page={pageSize}&page={pageNumber}";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        GitHubIssueEvent[] events = await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubIssueEventArray,
            "issue event list",
            cancellationToken);
        return events;
    }

    public async Task<GitHubIssue> CreateIssueAsync(
        string token,
        string owner,
        string name,
        string title,
        string? body,
        CancellationToken cancellationToken = default)
    {
        string path = $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/issues";
        GitHubIssueCreateRequest payload = new()
        {
            Title = title,
            Body = GitHubApiRequests.NormalizeLineEndings(body)
        };
        using HttpRequestMessage request = GitHubApiRequests.CreateJsonRequest(
            HttpMethod.Post,
            path,
            token,
            payload,
            GitHubJsonSerializerContext.Default.GitHubIssueCreateRequest);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        return await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubIssue,
            "issue",
            cancellationToken);
    }

    public async Task<GitHubIssue> UpdateIssueAsync(
        string token,
        string owner,
        string name,
        int issueNumber,
        string? title,
        string? body,
        string? state = null,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/issues/{issueNumber}";
        GitHubIssueUpdateRequest payload = new()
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
            GitHubJsonSerializerContext.Default.GitHubIssueUpdateRequest);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        return await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubIssue,
            "issue",
            cancellationToken);
    }

    public async Task<GitHubIssue> UpdateIssueMetadataAsync(
        string token,
        string owner,
        string name,
        int issueNumber,
        IReadOnlyList<string> assignees,
        IReadOnlyList<string> labels,
        int? milestone,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/issues/{issueNumber}";
        GitHubIssueMetadataUpdateRequest payload = new()
        {
            Assignees = assignees,
            Labels = labels,
            Milestone = milestone
        };
        using HttpRequestMessage request = GitHubApiRequests.CreateJsonRequest(
            HttpMethod.Patch,
            path,
            token,
            payload,
            GitHubJsonSerializerContext.Default.GitHubIssueMetadataUpdateRequest);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        return await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubIssue,
            "issue",
            cancellationToken);
    }
}
