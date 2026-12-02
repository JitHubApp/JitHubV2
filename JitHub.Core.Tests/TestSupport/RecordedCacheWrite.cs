using System;
using System.Collections.Generic;
using JitHub.Core.Services.GitHub.Caching;

namespace JitHub.Core.Tests.TestSupport;

/// <summary>One write to <see cref="MemoryGitHubCacheStore"/>.</summary>
internal sealed record RecordedCacheWrite(
    string AccessToken,
    string UserId,
    string RelativePath,
    string ResourceKind,
    TimeSpan Ttl,
    IReadOnlyList<string> Tags,
    GitHubRequestPriority Priority,
    object? Value,
    string? ETag,
    DateTimeOffset? LastModified);
