using JitHub.Core.Services.GitHub.Caching;

namespace JitHub.Core.Tests.TestSupport.Gists;

/// <summary>One request for a page of the signed-in account's gists.</summary>
internal sealed record GistPageRequest(
    string UserId,
    int Page,
    int PageSize,
    QueryFetchPolicy FetchPolicy,
    GitHubRequestPriority Priority);
