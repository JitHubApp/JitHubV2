using System.Text.Json.Serialization.Metadata;
using JitHub.Core.Services.GitHub.Caching;

namespace JitHub.Core.Services.PullRequests;

/// <summary>Describes one read of pull request data. It doesn't include the account or its token.</summary>
internal sealed record PullRequestRequest<T>(
    string RelativePath,
    JsonTypeInfo<T> JsonTypeInfo,
    string[] Tags)
    where T : class
{
    public GitHubRequestPriority Priority { get; init; } = GitHubRequestPriority.Visible;

    public string ResourceKind { get; init; } = GitHubCachePolicy.MutableResource;
}
