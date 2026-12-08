using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub.Gists;
using JitHub.Core.Services.Gists;
using JitHub.Core.ViewModels.Collections;

namespace JitHub.Core.ViewModels.Gists;

/// <summary>
/// Keeps the page's rows in step with the library. It builds the filtered, sorted list off the
/// UI thread, then moves, inserts and removes rows in small slices so a large library doesn't
/// block input. A newer projection, or a change of account, makes an older one stop.
/// </summary>
internal sealed class GistVisibleRows
{
    private readonly GistLibrary _library;
    private readonly GistBackgroundWork _work;
    private readonly IGistsPageProjection _page;
    private readonly SemaphoreSlim _applyGate = new(1, 1);
    private int _projectionVersion;
    private int _accountGeneration;
    private Task _scheduled = Task.CompletedTask;

    public GistVisibleRows(GistLibrary library, GistBackgroundWork work, IGistsPageProjection page)
    {
        _library = library;
        _work = work;
        _page = page;
    }

    /// <summary>How the last projection changed the rows.</summary>
    public GistProjectionApplyStatistics LastApplyStatistics { get; private set; }

    /// <summary>Adds <paramref name="gists"/> to the library off the UI thread, then shows the result.</summary>
    public async Task MergeAndApplyAsync(GitHubGist[] gists, CancellationToken cancellationToken)
    {
        await Task.Run(() => _library.Merge(gists), cancellationToken);
        await ApplyAsync(cancellationToken: cancellationToken);
    }

    /// <summary>Starts a projection for the page's lifetime, for a filter or sort change.</summary>
    public void Schedule()
    {
        Task projection = ApplyAsync(cancellationToken: _work.LifetimeToken);
        _scheduled = projection;
        _work.Track(projection);
    }

    /// <summary>Waits for the projection <see cref="Schedule"/> started last.</summary>
    public Task WaitForScheduledAsync(CancellationToken cancellationToken) =>
        _scheduled.WaitAsync(cancellationToken);

    /// <summary>Stops projections for the previous account and forgets their results.</summary>
    public void Reset()
    {
        Interlocked.Increment(ref _accountGeneration);
        Interlocked.Increment(ref _projectionVersion);
        LastApplyStatistics = default;
        _scheduled = Task.CompletedTask;
    }

    /// <summary>
    /// Shows the gists the search and filters match, then selects <paramref name="preferredSelectionId"/>,
    /// the current selection, or the first row.
    /// </summary>
    public async Task ApplyAsync(
        string? preferredSelectionId = null,
        CancellationToken cancellationToken = default)
    {
        int projectionVersion = Interlocked.Increment(ref _projectionVersion);
        int accountGeneration = Volatile.Read(ref _accountGeneration);
        string search = _page.SearchText;
        GistVisibilityFilter filter = _page.VisibilityFilter;
        GistLibrarySort sort = _page.Sort;
        GistLibraryProjectionSnapshot projection = await Task.Run(
            () => _library.CreateSnapshot(search, filter, sort),
            cancellationToken);
        if (!CanApply(projectionVersion, accountGeneration))
        {
            return;
        }

        await _applyGate.WaitAsync(cancellationToken);
        try
        {
            if (!CanApply(projectionVersion, accountGeneration))
            {
                return;
            }

            string? selectedId = preferredSelectionId ?? _page.SelectedGistItem?.StableKey;
            _page.RaiseVisibleProjectionApplying();
            try
            {
                LastApplyStatistics = await ApplyBudgetedAsync(projection, cancellationToken);
            }
            finally
            {
                _page.RaiseVisibleProjectionApplied();
            }

            GistViewItem? selection = selectedId is null
                ? null
                : _page.Gists.FirstOrDefault(item => string.Equals(item.StableKey, selectedId, StringComparison.Ordinal));
            if (selection is not null && !ReferenceEquals(selection, _page.SelectedGistItem))
            {
                _page.SelectedGistItem = selection;
            }
            else if (_page.SelectedGistItem is null && _page.Gists.Count > 0)
            {
                _page.SelectedGistItem = _page.Gists[0];
            }

            _page.UpdateEmptyState();
        }
        finally
        {
            _applyGate.Release();
        }
    }

    private bool CanApply(int projectionVersion, int accountGeneration) =>
        projectionVersion == Volatile.Read(ref _projectionVersion) &&
        accountGeneration == Volatile.Read(ref _accountGeneration);

    /// <summary>
    /// Moves the rows into the projection's order, yielding to the UI thread whenever a slice
    /// reaches <see cref="GistProjectionApplyPolicy"/>'s operation or time budget.
    /// </summary>
    private async Task<GistProjectionApplyStatistics> ApplyBudgetedAsync(
        GistLibraryProjectionSnapshot projection,
        CancellationToken cancellationToken)
    {
        KeyedObservableCollection<GistViewItem, GitHubGist> rows = _page.Gists;
        Dictionary<string, GistViewItem> existingItems = new(StringComparer.Ordinal);
        int operations = 0;
        int sliceOperations = 0;
        int maximumSliceOperations = 0;
        int yieldCount = 0;
        long sliceStarted = Stopwatch.GetTimestamp();

        async ValueTask RecordOperationAsync()
        {
            operations++;
            sliceOperations++;
            if (sliceOperations < GistProjectionApplyPolicy.MaximumOperationsPerSlice &&
                Stopwatch.GetElapsedTime(sliceStarted) < GistProjectionApplyPolicy.MaximumTimePerSlice)
            {
                return;
            }

            maximumSliceOperations = Math.Max(maximumSliceOperations, sliceOperations);
            yieldCount++;
            sliceOperations = 0;
            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();
            sliceStarted = Stopwatch.GetTimestamp();
        }

        foreach (GistViewItem item in rows)
        {
            existingItems.TryAdd(item.StableKey, item);
            await RecordOperationAsync();
        }

        for (int targetIndex = 0; targetIndex < projection.Items.Length; targetIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            GitHubGist gist = projection.Items[targetIndex];
            GistViewItem item;
            if (targetIndex < rows.Count &&
                string.Equals(rows[targetIndex].StableKey, gist.Id, StringComparison.Ordinal))
            {
                item = rows[targetIndex];
            }
            else if (existingItems.TryGetValue(gist.Id, out GistViewItem? existing))
            {
                item = existing;
                int currentIndex = rows.IndexOf(item);
                if (currentIndex >= 0 && currentIndex != targetIndex)
                {
                    rows.Move(currentIndex, targetIndex);
                }
            }
            else
            {
                item = GistViewItem.Create(gist);
                rows.Insert(targetIndex, item);
                existingItems[gist.Id] = item;
            }

            item.ApplyGist(gist);
            await RecordOperationAsync();
        }

        for (int index = rows.Count - 1; index >= 0; index--)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!projection.Keys.Contains(rows[index].StableKey))
            {
                rows.RemoveAt(index);
            }

            await RecordOperationAsync();
        }

        maximumSliceOperations = Math.Max(maximumSliceOperations, sliceOperations);
        return new GistProjectionApplyStatistics(
            projection.Items.Length,
            operations,
            yieldCount,
            maximumSliceOperations);
    }
}
