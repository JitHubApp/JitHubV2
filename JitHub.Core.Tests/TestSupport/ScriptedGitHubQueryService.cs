using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Services.GitHub;
using JitHub.Core.Services.GitHub.Caching;

namespace JitHub.Core.Tests.TestSupport;

/// <summary>
/// Records every query and answers it with the test's script. A script makes
/// a query fail by throwing.
/// </summary>
internal sealed class ScriptedGitHubQueryService : IGitHubQueryService
{
    private readonly Func<RecordedGitHubQuery, ScriptedGitHubResponse> _respond;

    public ScriptedGitHubQueryService(Func<RecordedGitHubQuery, ScriptedGitHubResponse> respond)
    {
        _respond = respond;
    }

    public List<RecordedGitHubQuery> Queries { get; } = [];

    /// <summary>The account and tags of each invalidation. The account is null if none was given.</summary>
    public List<(string? UserId, IReadOnlyList<string> Tags)> Invalidations { get; } = [];

    /// <summary>When set, each invalidation is recorded and then fails with this exception.</summary>
    public Exception? InvalidationFailure { get; set; }

    public Task<CachedResult<T>> GetAsync<T>(
        GitHubQuery<T> query,
        QueryFetchPolicy fetchPolicy,
        CancellationToken cancellationToken = default)
        where T : class =>
        RespondAsync(query, fetchPolicy, cancellationToken);

    public Task<CachedResult<T>> RefreshAsync<T>(
        GitHubQuery<T> query,
        CancellationToken cancellationToken = default)
        where T : class =>
        RespondAsync(query, fetchPolicy: null, cancellationToken);

    public Task InvalidateAsync(string cacheKey, CancellationToken cancellationToken = default) =>
        Task.FromException(new NotSupportedException("This fake only records tag invalidations."));

    public Task InvalidateTagsAsync(IReadOnlyCollection<string> tags, CancellationToken cancellationToken = default)
    {
        Invalidations.Add((null, tags.ToArray()));
        return InvalidationFailure is null ? Task.CompletedTask : Task.FromException(InvalidationFailure);
    }

    public Task InvalidateTagsAsync(
        string userId,
        IReadOnlyCollection<string> tags,
        CancellationToken cancellationToken = default)
    {
        Invalidations.Add((userId, tags.ToArray()));
        return InvalidationFailure is null ? Task.CompletedTask : Task.FromException(InvalidationFailure);
    }

    // If the script throws, the returned task fails, as it does in the real
    // service. The call itself doesn't throw.
    private Task<CachedResult<T>> RespondAsync<T>(
        GitHubQuery<T> query,
        QueryFetchPolicy? fetchPolicy,
        CancellationToken cancellationToken)
        where T : class
    {
        RecordedGitHubQuery recorded = new(
            query.AccessToken,
            query.UserId,
            query.Method,
            query.RelativePath,
            query.CacheKey,
            query.ResourceKind,
            query.Ttl,
            typeof(T),
            query.Tags?.ToArray() ?? [],
            query.Priority,
            query.AcceptMediaType,
            fetchPolicy);
        Queries.Add(recorded);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            ScriptedGitHubResponse response = _respond(recorded);
            return Task.FromResult(new CachedResult<T>(
                (T?)response.Value,
                response.CacheState,
                DateTimeOffset.UnixEpoch,
                DateTimeOffset.UnixEpoch.AddMinutes(5),
                response.IsRefreshInProgress,
                response.RefreshError));
        }
        catch (Exception exception)
        {
            return Task.FromException<CachedResult<T>>(exception);
        }
    }
}
