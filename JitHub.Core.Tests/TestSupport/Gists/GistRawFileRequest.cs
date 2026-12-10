using JitHub.Core.Services.GitHub.Caching;

namespace JitHub.Core.Tests.TestSupport.Gists;

/// <summary>One request for a gist file's full content.</summary>
internal sealed record GistRawFileRequest(
    string UserId,
    string RawUrl,
    QueryFetchPolicy FetchPolicy,
    GitHubRequestPriority Priority);
