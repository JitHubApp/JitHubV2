using JitHub.Core.Services.GitHub.Caching;

namespace JitHub.Core.Tests.TestSupport.Gists;

/// <summary>One request for a gist's files.</summary>
internal sealed record GistDetailRequest(
    string UserId,
    string GistId,
    QueryFetchPolicy FetchPolicy,
    GitHubRequestPriority Priority);
