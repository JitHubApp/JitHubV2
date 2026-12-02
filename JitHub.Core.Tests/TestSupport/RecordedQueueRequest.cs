using JitHub.Core.Services.GitHub.Caching;

namespace JitHub.Core.Tests.TestSupport;

/// <summary>One request given to <see cref="RecordingGitHubRequestQueue"/>.</summary>
/// <param name="AccountPartition">The account, or null if the request named none.</param>
internal sealed record RecordedQueueRequest(
    string? AccountPartition,
    string DedupeKey,
    GitHubRequestPriority Priority);
