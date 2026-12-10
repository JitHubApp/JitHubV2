using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub.Gists;
using JitHub.Core.Services.Gists;
using JitHub.Core.Services.Telemetry;

namespace JitHub.Core.ViewModels.Gists;

/// <summary>
/// Creates, edits and deletes gists. Once GitHub accepts a change it counts as saved, even when
/// the page can't show it yet; a warning says so and synchronization catches up. Each change
/// restarts synchronization when it ends.
/// </summary>
internal sealed class GistMutations
{
    private readonly IGitHubGistQueryService _queryService;
    private readonly GistAccountSession _session;
    private readonly GistLibrary _library;
    private readonly GistVisibleRows _rows;
    private readonly GistLibrarySynchronizer _synchronizer;
    private readonly GistBackgroundWork _work;
    private readonly GistsPageTelemetry _telemetry;
    private readonly IGistsPageProjection _page;

    public GistMutations(
        IGitHubGistQueryService queryService,
        GistAccountSession session,
        GistLibrary library,
        GistVisibleRows rows,
        GistLibrarySynchronizer synchronizer,
        GistBackgroundWork work,
        GistsPageTelemetry telemetry,
        IGistsPageProjection page)
    {
        _queryService = queryService;
        _session = session;
        _library = library;
        _rows = rows;
        _synchronizer = synchronizer;
        _work = work;
        _telemetry = telemetry;
        _page = page;
    }

    public Task<bool> CreateAsync(GistEditorSession editor, CancellationToken cancellationToken) =>
        RunOwnedAsync("create", token => CreateCoreAsync(editor, token), cancellationToken);

    public Task<bool> UpdateSelectedAsync(GistEditorSession editor, CancellationToken cancellationToken) =>
        RunOwnedAsync("edit", token => UpdateSelectedCoreAsync(editor, token), cancellationToken);

    public Task<bool> DeleteSelectedAsync(CancellationToken cancellationToken) =>
        RunOwnedAsync("delete", DeleteSelectedCoreAsync, cancellationToken);

    /// <summary>
    /// Runs a change under the page's mutation source, which replaces the previous change's,
    /// and reports how it went.
    /// </summary>
    private async Task<bool> RunOwnedAsync(
        string action,
        Func<CancellationToken, Task<bool>> operation,
        CancellationToken cancellationToken)
    {
        Stopwatch stopwatch = Stopwatch.StartNew();
        CancellationTokenSource source = _work.Replace(GistOperation.Mutation, cancellationToken);
        Task<bool> operationTask = operation(source.Token);
        _work.Track(operationTask, source);
        bool succeeded = await operationTask;
        _telemetry.TrackAction(action, succeeded ? "success" : "error", stopwatch.Elapsed);
        return succeeded;
    }

    private async Task<bool> CreateCoreAsync(GistEditorSession editor, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _session.RefreshAsync(cancellationToken);
        if (!_session.TryGet(out string accessToken, out _))
        {
            _page.ShowError(GistsPageText.SignInToCreate);
            return false;
        }

        return await CommitAsync<GitHubGist>(
            accessToken,
            (token, userId, cancellation) =>
                _queryService.CreateAsync(token, userId, editor.BuildCreateRequest(), cancellation),
            created => _library.Upsert(created),
            static created => created.Id,
            "gists-create-local-projection",
            GistsPageText.CreateFailed,
            cancellationToken);
    }

    private async Task<bool> UpdateSelectedCoreAsync(GistEditorSession editor, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _session.RefreshAsync(cancellationToken);
        if (_page.SelectedGistItem is not { } selected || !_session.TryGet(out string accessToken, out _))
        {
            return false;
        }

        string gistId = selected.StableKey;
        return await CommitAsync<GitHubGist>(
            accessToken,
            (token, userId, cancellation) =>
                _queryService.UpdateAsync(token, userId, gistId, editor.BuildUpdateRequest(selected.Gist), cancellation),
            updated =>
            {
                _library.Upsert(updated);
                selected.ApplyGist(updated);
                _page.ApplySelectedDetail(updated);
            },
            _ => gistId,
            "gists-update-local-projection",
            GistsPageText.UpdateFailed,
            cancellationToken);
    }

    private async Task<bool> DeleteSelectedCoreAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _session.RefreshAsync(cancellationToken);
        if (_page.SelectedGistItem is not { } selected || !_session.TryGet(out string accessToken, out _))
        {
            return false;
        }

        string gistId = selected.StableKey;
        return await CommitAsync<bool>(
            accessToken,
            (token, userId, cancellation) =>
                _queryService.DeleteAsync(token, userId, gistId, cancellation),
            _ =>
            {
                _library.Remove(gistId);
                _page.SelectedGistItem = null;
            },
            static _ => null,
            "gists-delete-local-projection",
            GistsPageText.DeleteFailed,
            cancellationToken);
    }

    /// <summary>
    /// Checks write access, sends the change to GitHub, then shows it on the page.
    /// </summary>
    /// <param name="sendAsync">Sends the change with the token and user id read after the scope check.</param>
    /// <param name="applyLocally">Records GitHub's result in the library and on the page.</param>
    /// <param name="selectAfterwards">The gist to select once the rows show the change, if any.</param>
    /// <param name="projectionFailureCategory">How to report a failure to show an accepted change.</param>
    /// <param name="failureMessage">The error when GitHub doesn't accept the change.</param>
    private async Task<bool> CommitAsync<T>(
        string accessToken,
        Func<string, string, CancellationToken, Task<GistMutationResult<T>>> sendAsync,
        Action<T> applyLocally,
        Func<T, string?> selectAfterwards,
        string projectionFailureCategory,
        string failureMessage,
        CancellationToken cancellationToken)
    {
        if (!await EnsureWriteAccessAsync(accessToken))
        {
            return false;
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (!_session.TryGet(out accessToken, out string userId))
        {
            _page.ShowError(GistsPageText.AuthenticationLost);
            return false;
        }

        _page.BeginMutation();
        _page.IsMutating = true;
        bool remoteCommitted = false;
        bool durabilityDegraded = false;
        try
        {
            GistMutationResult<T> mutation = await sendAsync(accessToken, userId, cancellationToken);
            remoteCommitted = true;
            durabilityDegraded = mutation.IsDurabilityDegraded;
            T value = mutation.Value;
            _page.ClearError();
            bool projectionFailed = !await TryShowAsync(() => applyLocally(value), selectAfterwards(value));
            _page.ShowPostCommitWarning(mutation.IsDurabilityDegraded, projectionFailed);
            return true;
        }
        catch (Exception ex) when (remoteCommitted)
        {
            HandledFailureReporter.Report(ex, projectionFailureCategory);
            _page.ClearError();
            _page.ShowPostCommitWarning(durabilityDegraded, projectionFailed: true);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _page.ShowError(failureMessage);
            return false;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return false;
        }
        finally
        {
            _page.IsMutating = false;
            RestartSynchronization(remoteCommitted, durabilityDegraded, cancellationToken);
        }
    }

    /// <summary>Makes sure the token may write gists, asking to reconnect when it can't.</summary>
    private async Task<bool> EnsureWriteAccessAsync(string accessToken)
    {
        if (await _session.EnsureGistScopeAsync(accessToken))
        {
            return true;
        }

        _page.ShowError(GistsPageText.ReconnectToWrite);
        _telemetry.TrackAction("scope_upgrade", "error");
        return false;
    }

    /// <summary>Shows an accepted change. Returns false, after reporting it, when that fails.</summary>
    private async Task<bool> TryShowAsync(Action applyLocally, string? preferredSelectionId)
    {
        try
        {
            applyLocally();
            await _rows.ApplyAsync(preferredSelectionId, CancellationToken.None);
            return true;
        }
        catch (Exception ex)
        {
            HandledFailureReporter.Report(ex, "gists-local-projection");
            return false;
        }
    }

    /// <summary>
    /// Restarts synchronization after a change, unless the page stopped or the change was
    /// cancelled before GitHub accepted it.
    /// </summary>
    private void RestartSynchronization(
        bool remoteCommitted,
        bool durabilityDegraded,
        CancellationToken cancellationToken)
    {
        if (!_page.IsInitialized || (!remoteCommitted && cancellationToken.IsCancellationRequested))
        {
            return;
        }

        try
        {
            _synchronizer.Restart(remoteCommitted, durabilityDegraded);
        }
        catch (Exception ex)
        {
            HandledFailureReporter.Report(ex, "gists-reconciliation-schedule");
            if (remoteCommitted)
            {
                _page.ClearError();
                _page.ShowPostCommitWarning(durabilityDegraded, projectionFailed: true);
            }
        }
    }
}
