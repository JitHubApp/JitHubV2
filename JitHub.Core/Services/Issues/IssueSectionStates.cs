using JitHub.Core.Helpers;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.Me;

namespace JitHub.Core.Services.Issues;

/// <summary>Creates section states from what the shared query service returned.</summary>
internal static class IssueSectionStates
{
    /// <summary>Creates the state for a result. If it has a refresh error, this also reports that error.</summary>
    public static IssueSectionState FromResult<T>(CachedResult<T> result)
        where T : class =>
        new(
            result.CacheState,
            result.IsRefreshInProgress,
            result.RefreshError is null
                ? null
                : UserFacingError.For(result.RefreshError, UserFacingErrorKind.Refresh, "issue-section"));

    /// <summary>Creates an empty section for one that couldn't finish loading.</summary>
    public static IssuePagedSection<T> CreateFailedSection<T>()
        where T : class =>
        new([], new IssueSectionState(
            CacheState.Error,
            ErrorMessage: "Refresh failed.",
            Completeness: PagedDataCompleteness.Partial));
}
