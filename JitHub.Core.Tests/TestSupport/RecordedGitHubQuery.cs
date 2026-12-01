using System;
using System.Collections.Generic;
using System.Net.Http;
using JitHub.Core.Services.GitHub.Caching;

namespace JitHub.Core.Tests.TestSupport;

/// <summary>One query sent to <see cref="ScriptedGitHubQueryService"/>.</summary>
/// <param name="FetchPolicy">The policy for a read, or null for a refresh.</param>
internal sealed record RecordedGitHubQuery(
    string AccessToken,
    string UserId,
    HttpMethod Method,
    string RelativePath,
    string CacheKey,
    string ResourceKind,
    TimeSpan Ttl,
    Type ResultType,
    IReadOnlyList<string> Tags,
    GitHubRequestPriority Priority,
    string? AcceptMediaType,
    QueryFetchPolicy? FetchPolicy)
{
    public bool IsRefresh => FetchPolicy is null;
}
