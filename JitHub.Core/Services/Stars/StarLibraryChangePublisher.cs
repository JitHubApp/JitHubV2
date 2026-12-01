using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Services.GitHub;
using JitHub.Core.Services.GitHub.Caching;

namespace JitHub.Core.Services.Stars;

/// <summary>
/// Tells the rest of the app that an account's stars changed.
/// </summary>
internal sealed class StarLibraryChangePublisher
{
    private static readonly IReadOnlyList<string> StarMutationCacheTags =
        (string[])["me-stars", "star-library", "profile-stars", "dashboard-starred-repos"];

    private readonly IGitHubQueryService _cacheQueryService;
    private readonly Action<StarLibraryChangedEventArgs> _raiseChanged;

    public StarLibraryChangePublisher(
        IGitHubQueryService cacheQueryService,
        Action<StarLibraryChangedEventArgs> raiseChanged)
    {
        _cacheQueryService = cacheQueryService;
        _raiseChanged = raiseChanged;
    }

    public void RaiseChanged(string userId, StarLibraryChangeKind kind) =>
        _raiseChanged(new StarLibraryChangedEventArgs(userId, kind));

    /// <summary>
    /// Invalidates cached star lists outside the library, such as those on Home and profiles.
    /// </summary>
    public Task InvalidateStarViewsAsync(string userId, CancellationToken cancellationToken) =>
        _cacheQueryService.InvalidateTagsAsync(
            GitHubAccountPartition.Require(userId),
            StarMutationCacheTags,
            cancellationToken);
}
