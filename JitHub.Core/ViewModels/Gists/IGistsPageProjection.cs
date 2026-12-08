using JitHub.Core.Models.GitHub.Gists;
using JitHub.Core.Services.Gists;
using JitHub.Core.ViewModels.Collections;

namespace JitHub.Core.ViewModels.Gists;

/// <summary>
/// The Gists page as its loaders and <see cref="GistMutations"/> see it: the filters it shows,
/// its rows and selection, and the state they set on it.
/// </summary>
internal interface IGistsPageProjection
{
    string SearchText { get; }

    GistVisibilityFilter VisibilityFilter { get; }

    GistLibrarySort Sort { get; }

    KeyedObservableCollection<GistViewItem, GitHubGist> Gists { get; }

    GistViewItem? SelectedGistItem { get; set; }

    GistFileViewItem? SelectedFile { get; }

    bool IsLoadingMore { get; set; }

    bool IsDetailLoading { get; set; }

    bool IsMutating { get; set; }

    bool IsFullFileLoading { get; set; }

    bool IsErrorVisible { get; set; }

    bool IsDurabilityWarningVisible { get; set; }

    string DurabilityWarningMessage { get; set; }

    /// <summary>True from initialization until the page stops, signed in or not.</summary>
    bool IsInitialized { get; }

    void ShowError(string message);

    void ClearError();

    /// <summary>Shows or hides the warning after GitHub accepted a change.</summary>
    void ShowPostCommitWarning(bool isDurabilityDegraded, bool projectionFailed);

    void UpdateEmptyState();

    /// <summary>Shows <paramref name="gist"/>'s files, keeping the selected file when it is still there.</summary>
    void ApplySelectedDetail(GitHubGist gist);

    /// <summary>Tells the page the selected file's content changed in place.</summary>
    void NotifySelectedFileContentChanged();

    /// <summary>
    /// Stops synchronization and detail and full-file loads, and makes them ignore their results,
    /// so they can't overwrite a change being saved.
    /// </summary>
    void BeginMutation();

    void RaiseVisibleProjectionApplying();

    void RaiseVisibleProjectionApplied();
}
