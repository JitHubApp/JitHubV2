namespace JitHub.Core.ViewModels.Gists;

/// <summary>The Gists page's error and warning messages.</summary>
internal static class GistsPageText
{
    public const string SignInRequired = "Sign in to view and manage gists.";
    public const string LoadFailed = "Gists could not be loaded.";
    public const string SyncUnavailable = "Showing saved gists. Sync is temporarily unavailable.";
    public const string SyncSafetyLimit = "Gist synchronization reached its safety limit. Saved rows remain available.";
    public const string SyncFailed = "Gists could not be synchronized.";
    public const string OfflineComplete = "Offline. Showing all saved gists.";
    public const string DetailUnavailable = "Showing saved gist details. The latest files are temporarily unavailable.";
    public const string FullFileFailed = "The full Gist file could not be loaded. The partial preview remains visible.";
    public const string SignInToCreate = "Sign in to create a gist.";
    public const string AuthenticationLost = "GitHub authentication is unavailable after reconnecting.";
    public const string ReconnectToWrite = "Reconnect GitHub to create or change gists. Your current draft is still available.";
    public const string CreateFailed = "The gist could not be created. Your draft is still available.";
    public const string UpdateFailed = "The gist could not be saved. Your edits are still available.";
    public const string DeleteFailed = "The gist could not be deleted. Nothing was removed locally.";

    /// <summary>The offline message when only part of the library is cached.</summary>
    public static string OfflinePartial(int cachedCount) =>
        $"Offline. Showing {cachedCount} cached gists; the library may be incomplete.";

    /// <summary>
    /// The warning after GitHub accepted a change that JitHub could not fully record,
    /// or null when it recorded the change.
    /// </summary>
    public static string? PostCommitWarning(bool isDurabilityDegraded, bool projectionFailed) =>
        (isDurabilityDegraded, projectionFailed) switch
        {
            (false, false) => null,
            (true, true) =>
                "GitHub completed the change, but JitHub could not refresh the local view or save offline recovery data. JitHub will reconcile in the background.",
            (true, false) =>
                "GitHub completed the change, but JitHub could not save offline recovery data. Keep JitHub online until synchronization completes.",
            _ =>
                "GitHub completed the change, but JitHub could not refresh the local view. JitHub will reconcile in the background."
        };
}
