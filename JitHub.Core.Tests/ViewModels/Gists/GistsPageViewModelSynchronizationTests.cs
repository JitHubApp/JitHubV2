using JitHub.Core.Models.GitHub.Gists;
using JitHub.Core.Services.Gists;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.Telemetry;
using JitHub.Core.Tests.TestSupport;
using JitHub.Core.Tests.TestSupport.Gists;
using JitHub.Core.ViewModels.Gists;
using Xunit;

namespace JitHub.Core.Tests.ViewModels.Gists;

public sealed class GistsPageViewModelSynchronizationTests
{
    [Fact]
    public async Task Synchronization_ReadsPagesUntilAShortPage()
    {
        await using GistsPageHarness harness = new();
        GitHubGist[] library = GistTestData.Library(205);
        harness.Service.SynchronizationPage = page => library.Skip((page - 1) * GistsPageHarness.PageSize).Take(GistsPageHarness.PageSize).ToArray();
        GistsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();
        await WaitForSynchronizationAsync(viewModel);

        Assert.Equal(205, viewModel.Gists.Count);
        Assert.Equal(
            [1, 2, 3],
            harness.Service.PageRequests
                .Where(static request => request.FetchPolicy == QueryFetchPolicy.NetworkOnly)
                .Select(static request => request.Page));
        Assert.All(
            harness.Service.PageRequests.Where(static request => request.FetchPolicy == QueryFetchPolicy.NetworkOnly),
            static request =>
            {
                Assert.Equal(GistsPageHarness.PageSize, request.PageSize);
                Assert.Equal(GitHubRequestPriority.BackgroundRefresh, request.Priority);
                Assert.Equal("42", request.UserId);
            });
        RecordedTelemetryEvent reconciled = Assert.Single(
            harness.Events("gists.list.loaded"),
            static entry => entry.Properties["phase"] == "reconciliation");
        Assert.Equal("Fresh", reconciled.Properties["cache_state"]);
        Assert.Equal("success", reconciled.Properties["result"]);
        Assert.Equal(TelemetryTaxonomy.CountBucket(205), reconciled.Properties["count_bucket"]);
        Assert.False(string.IsNullOrWhiteSpace(reconciled.Properties["duration_bucket"]));
    }

    [Fact]
    public async Task AuthoritativeReconciliation_RemovesMissingSelectionAndSelectsExistingRow()
    {
        await using GistsPageHarness harness = new();
        harness.Service.CachedLibrary = new GistCachedLibrarySnapshot([GistTestData.Gist("removed", "Removed")], 1, true, CacheState.Stale);
        harness.Service.SynchronizationItems = [GistTestData.Gist("remaining", "Remaining")];
        GistsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();
        await harness.Service.SynchronizationCompleted.Task.WaitAsync(AsyncTestWait.HangGuard);
        await AsyncTestWait.UntilAsync(() => viewModel.SelectedGistItem?.StableKey == "remaining");

        Assert.Single(viewModel.Gists);
        Assert.Equal("remaining", viewModel.SelectedGistItem?.StableKey);
        Assert.DoesNotContain(viewModel.Gists, static gist => gist.StableKey == "removed");
    }

    [Fact]
    public async Task Reconciliation_KeepsASelectionThatStillExists()
    {
        await using GistsPageHarness harness = new();
        GitHubGist[] library = GistTestData.Library(3);
        harness.Service.CachedLibrary = GistTestData.Cached(library);
        harness.Service.SynchronizationItems = [library[1], library[2]];
        harness.Service.CachedDetailIsFresh = true;
        harness.Service.BlockSynchronization = true;
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();
        GistViewItem selected = viewModel.Gists[2];
        viewModel.SelectedGistItem = selected;
        await viewModel.StopAsync();
        harness.Service.BlockSynchronization = false;

        await viewModel.InitializeAsync();
        await WaitForSynchronizationAsync(viewModel);

        Assert.Equal(["gist-002", "gist-003"], viewModel.Gists.Select(static row => row.StableKey));
        Assert.Same(selected, viewModel.SelectedGistItem);
    }

    [Fact]
    public async Task Synchronization_UpdatesRowsInPlace()
    {
        await using GistsPageHarness harness = new();
        DateTimeOffset updated = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        harness.Service.CachedLibrary = GistTestData.Cached([GistTestData.Gist("one", "Before", updatedAt: updated)]);
        harness.Service.SynchronizationItems = [GistTestData.Gist("one", "After", updatedAt: updated)];
        harness.Service.CachedDetailIsFresh = true;
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();
        GistViewItem row = Assert.Single(viewModel.Gists);

        await WaitForSynchronizationAsync(viewModel);

        Assert.Same(row, Assert.Single(viewModel.Gists));
        Assert.Equal("After", row.Title);
    }

    [Fact]
    public async Task Synchronization_KeepsFileContentAlreadyLoaded()
    {
        await using GistsPageHarness harness = new();
        GitHubGist cached = GistTestData.Gist("one", "Notes");
        GitHubGist listed = GistTestData.Gist("one", "Notes");
        listed.Files["sample.txt"].Content = null;
        listed.Files["sample.txt"].RawUrl = null;
        listed.Files["sample.txt"].Truncated = true;
        harness.Service.CachedLibrary = GistTestData.Cached([cached]);
        harness.Service.SynchronizationItems = [listed];
        harness.Service.CachedDetailIsFresh = true;
        GistsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();
        await WaitForSynchronizationAsync(viewModel);

        GitHubGistFile file = viewModel.SelectedGistItem!.Gist.Files["sample.txt"];
        Assert.Same(listed, viewModel.SelectedGistItem.Gist);
        Assert.Equal("content", file.Content);
        Assert.Equal(GistTestData.SampleRawUrl, file.RawUrl);
        Assert.False(file.Truncated);
        GistEditorSession session = viewModel.CreateEditEditorSession()!;
        Assert.True(session.Files[0].IsContentAvailable);
        Assert.Equal("content", session.Files[0].Content);
    }

    [Fact]
    public async Task Synchronization_KeepsTheTruncationOfAPartialFile()
    {
        await using GistsPageHarness harness = new();
        GitHubGist cached = GistTestData.Gist("one", "Notes", truncated: true);
        GitHubGist listed = GistTestData.Gist("one", "Notes", truncated: true);
        listed.Files["sample.txt"].Content = string.Empty;
        harness.Service.CachedLibrary = GistTestData.Cached([cached]);
        harness.Service.SynchronizationItems = [listed];
        harness.Service.CachedDetailIsFresh = true;
        GistsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();
        await WaitForSynchronizationAsync(viewModel);

        GitHubGistFile file = viewModel.SelectedGistItem!.Gist.Files["sample.txt"];
        Assert.Equal("partial", file.Content);
        Assert.True(file.Truncated);
    }

    [Fact]
    public async Task Synchronization_ClearsAnEarlierErrorWhenItSucceeds()
    {
        await using GistsPageHarness harness = new();
        GitHubGist gist = GistTestData.Gist("one", "Notes");
        harness.Service.CachedLibrary = GistTestData.Cached([gist]);
        harness.Service.SynchronizationItems = [gist];
        harness.Service.FailDetail = true;
        GistsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();
        await WaitForSynchronizationAsync(viewModel);

        Assert.False(viewModel.IsErrorVisible);
        Assert.Equal("Showing saved gist details. The latest files are temporarily unavailable.", viewModel.ErrorMessage);
    }

    [Fact]
    public async Task Synchronization_ClearsADurabilityWarningWhenItSucceeds()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.MutationDurability = GistMutationDurability.Degraded;
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();
        GistEditorSession session = viewModel.CreateNewEditorSession();
        harness.Service.BlockSynchronization = false;
        harness.Service.SynchronizationItems = [GistTestData.Gist("created", string.Empty)];
        System.Collections.Concurrent.ConcurrentQueue<bool> warnings = new();
        viewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(GistsPageViewModel.IsDurabilityWarningVisible))
            {
                warnings.Enqueue(viewModel.IsDurabilityWarningVisible);
            }
        };

        Assert.True(await viewModel.CreateGistAsync(session));
        await AsyncTestWait.UntilAsync(() => !viewModel.IsDurabilityWarningVisible, "the warning to clear");

        Assert.Equal([true, false], warnings);
        Assert.Equal(string.Empty, viewModel.DurabilityWarningMessage);
    }

    [Fact]
    public async Task SynchronizationFailure_WithNoGists_SaysSynchronizationFailed()
    {
        await using GistsPageHarness harness = new();
        harness.Service.FailSynchronization = true;
        GistsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();
        await WaitForSynchronizationAsync(viewModel);

        Assert.True(viewModel.IsErrorVisible);
        Assert.Equal("Gists could not be synchronized.", viewModel.ErrorMessage);
        RecordedTelemetryEvent failed = Assert.Single(
            harness.Events("gists.list.loaded"),
            static entry => entry.Properties["phase"] == "reconciliation");
        Assert.Equal("Error", failed.Properties["cache_state"]);
        Assert.Equal("error", failed.Properties["result"]);
        Assert.Equal(TelemetryTaxonomy.CountBucket(0), failed.Properties["count_bucket"]);
        Assert.False(string.IsNullOrWhiteSpace(failed.Properties["duration_bucket"]));
    }

    [Fact]
    public async Task SynchronizationFailure_WithACompleteCache_SaysAllSavedGistsShow()
    {
        await using GistsPageHarness harness = new();
        harness.Service.CachedLibrary = GistTestData.Cached(GistTestData.Library(3), isComplete: true);
        harness.Service.FailSynchronization = true;
        GistsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();
        await WaitForSynchronizationAsync(viewModel);

        Assert.Equal("Offline. Showing all saved gists.", viewModel.ErrorMessage);
        Assert.Equal(3, viewModel.Gists.Count);
    }

    [Fact]
    public async Task SynchronizationFailure_WithAPartialCache_SaysTheLibraryMayBeIncomplete()
    {
        await using GistsPageHarness harness = new();
        harness.Service.CachedLibrary = GistTestData.Cached(GistTestData.Library(3), isComplete: false);
        harness.Service.FailSynchronization = true;
        GistsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();
        await WaitForSynchronizationAsync(viewModel);

        Assert.Equal("Offline. Showing 3 cached gists; the library may be incomplete.", viewModel.ErrorMessage);
    }

    [Theory]
    [InlineData(99, "Offline. Showing all saved gists.")]
    [InlineData(100, "Offline. Showing 100 cached gists; the library may be incomplete.")]
    public async Task SynchronizationFailure_AfterTheFirstPage_JudgesCompletenessFromItsSize(int count, string expected)
    {
        await using GistsPageHarness harness = new();
        harness.Service.SynchronizationItems = GistTestData.Library(count);
        harness.Service.FailSynchronization = true;
        GistsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();
        await WaitForSynchronizationAsync(viewModel);

        Assert.Equal(expected, viewModel.ErrorMessage);
    }

    [Fact]
    public async Task Synchronization_StopsAtItsSafetyLimit()
    {
        await using GistsPageHarness harness = new();
        GitHubGist[] fullPage = GistTestData.Library(GistsPageHarness.PageSize);
        harness.Service.CachedLibrary = GistTestData.Cached(fullPage);
        harness.Service.SynchronizationItems = fullPage;
        harness.Service.CachedDetailIsFresh = true;
        GistsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();
        await WaitForSynchronizationAsync(viewModel);

        Assert.Equal(1000, harness.Service.PageRequests.Count(static request => request.FetchPolicy == QueryFetchPolicy.NetworkOnly));
        Assert.True(viewModel.IsErrorVisible);
        Assert.Equal("Gist synchronization reached its safety limit. Saved rows remain available.", viewModel.ErrorMessage);
        Assert.Equal(GistsPageHarness.PageSize, viewModel.Gists.Count);
        Assert.DoesNotContain(harness.Events("gists.list.loaded"), static entry => entry.Properties["phase"] == "reconciliation");
    }

    [Fact]
    public async Task Synchronization_KeepsFileContentTheDetailLoaded()
    {
        await using GistsPageHarness harness = new();
        GitHubGist listed = ListedWithoutContent();
        harness.Service.CachedLibrary = GistTestData.Cached([ListedWithoutContent()]);
        harness.Service.CachedDetail = GistTestData.Gist("one", "Notes");
        harness.Service.CachedDetailIsFresh = true;
        harness.Service.SynchronizationItems = [listed];
        GistsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();
        await WaitForSynchronizationAsync(viewModel);

        Assert.Same(listed, viewModel.SelectedGistItem!.Gist);
        GistEditorSession session = viewModel.CreateEditEditorSession()!;
        Assert.True(session.Files[0].IsContentAvailable);
        Assert.Equal("content", session.Files[0].Content);
    }

    /// <summary>A gist as a list page sends it: its file has no content.</summary>
    private static GitHubGist ListedWithoutContent()
    {
        GitHubGist gist = GistTestData.Gist("one", "Notes");
        gist.Files["sample.txt"].Content = null;
        gist.Files["sample.txt"].Truncated = true;
        return gist;
    }

    private static Task WaitForSynchronizationAsync(GistsPageViewModel viewModel) =>
        AsyncTestWait.UntilAsync(() => !viewModel.IsLoadingMore, "synchronization to finish");
}
