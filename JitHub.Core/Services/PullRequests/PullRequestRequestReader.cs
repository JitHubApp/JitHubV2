using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Services.GitHub;
using JitHub.Core.Services.GitHub.Caching;

namespace JitHub.Core.Services.PullRequests;

/// <summary>
/// Sends pull request reads and invalidations to the shared query service. An
/// invalid account throws before anything is sent, from the call itself rather
/// than the returned task.
/// </summary>
internal sealed class PullRequestRequestReader
{
    private readonly IGitHubQueryService _queryService;

    public PullRequestRequestReader(IGitHubQueryService queryService)
    {
        _queryService = queryService;
    }

    /// <param name="fetchPolicy">
    /// <see cref="QueryFetchPolicy.NetworkOnly"/> gets the data from GitHub. Any
    /// other policy is passed to the query service.
    /// </param>
    public Task<CachedResult<T>> ReadAsync<T>(
        string accessToken,
        string userId,
        PullRequestRequest<T> request,
        QueryFetchPolicy fetchPolicy,
        CancellationToken cancellationToken)
        where T : class
    {
        GitHubQuery<T> query = CreateQuery(accessToken, userId, request);
        return fetchPolicy == QueryFetchPolicy.NetworkOnly
            ? _queryService.RefreshAsync(query, cancellationToken)
            : _queryService.GetAsync(query, fetchPolicy, cancellationToken);
    }

    public Task InvalidateAsync(string userId, IReadOnlyCollection<string> tags, CancellationToken cancellationToken) =>
        _queryService.InvalidateTagsAsync(GitHubAccountPartition.Require(userId), tags, cancellationToken);

    private static GitHubQuery<T> CreateQuery<T>(string accessToken, string userId, PullRequestRequest<T> request)
        where T : class
    {
        string normalizedUserId = GitHubAccountPartition.Resolve(accessToken, userId);
        return new GitHubQuery<T>(
            accessToken,
            normalizedUserId,
            HttpMethod.Get,
            request.RelativePath,
            GitHubQueryKeys.Create(normalizedUserId, HttpMethod.Get, request.RelativePath),
            request.ResourceKind,
            GitHubCachePolicy.TtlForResource(request.ResourceKind),
            request.JsonTypeInfo,
            request.Tags,
            request.Priority);
    }
}
