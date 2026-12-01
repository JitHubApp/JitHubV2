using System;
using System.Text.Json.Serialization.Metadata;
using JitHub.Core.Services.GitHub.Caching;

namespace JitHub.Core.Services.Issues;

/// <summary>Describes one request for issue data. It doesn't include the account or its token.</summary>
/// <param name="CreatePreviewValue">Creates the data to use instead for the public access token.</param>
internal sealed record IssueRequest<T>(
    string RelativePath,
    JsonTypeInfo<T> JsonTypeInfo,
    string[] Tags,
    Func<T> CreatePreviewValue)
    where T : class
{
    public GitHubRequestPriority Priority { get; init; } = GitHubRequestPriority.Visible;

    public string ResourceKind { get; init; } = GitHubCachePolicy.MutableResource;

    public string? AcceptMediaType { get; init; }
}
