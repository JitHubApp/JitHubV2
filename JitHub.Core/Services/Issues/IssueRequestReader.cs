using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Services.Authentication;
using JitHub.Core.Services.GitHub;
using JitHub.Core.Services.GitHub.Caching;

namespace JitHub.Core.Services.Issues;

/// <summary>
/// Reads issue data through the shared query service. The public access token
/// gets preview data instead, and nothing is sent.
/// </summary>
internal sealed class IssueRequestReader
{
    private readonly IGitHubQueryService _queryService;

    public IssueRequestReader(IGitHubQueryService queryService)
    {
        _queryService = queryService;
    }

    /// <param name="refresh">
    /// True to get the data from GitHub. False to use saved data first, even if it's out of date.
    /// </param>
    public Task<CachedResult<T>> ReadAsync<T>(
        string accessToken,
        string userId,
        IssueRequest<T> request,
        bool refresh,
        CancellationToken cancellationToken)
        where T : class
    {
        if (GitHubAuthenticationConstants.IsPublicAccessToken(accessToken))
        {
            return Task.FromResult(CreatePreviewResult(request.CreatePreviewValue()));
        }

        GitHubQuery<T> query = CreateQuery(accessToken, userId, request);
        return refresh
            ? _queryService.RefreshAsync(query, cancellationToken)
            : _queryService.GetAsync(query, QueryFetchPolicy.StaleFirst, cancellationToken);
    }

    private static GitHubQuery<T> CreateQuery<T>(string accessToken, string userId, IssueRequest<T> request)
        where T : class
    {
        string partition = GitHubAccountPartition.Resolve(accessToken, userId);
        return new GitHubQuery<T>(
            accessToken,
            partition,
            HttpMethod.Get,
            request.RelativePath,
            GitHubQueryKeys.Create(partition, HttpMethod.Get, request.RelativePath),
            request.ResourceKind,
            GitHubCachePolicy.TtlForResource(request.ResourceKind),
            request.JsonTypeInfo,
            request.Tags,
            request.Priority,
            request.AcceptMediaType);
    }

    private static CachedResult<T> CreatePreviewResult<T>(T value)
        where T : class =>
        new(value, CacheState.Fresh, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMinutes(5));
}
