using System;
using JitHub.Core.Services.GitHub.Caching;

namespace JitHub.Core.Tests.TestSupport;

/// <summary>What <see cref="ScriptedGitHubQueryService"/> returns for one query.</summary>
internal sealed record ScriptedGitHubResponse(
    object? Value,
    CacheState CacheState = CacheState.Fresh,
    bool IsRefreshInProgress = false,
    Exception? RefreshError = null);
