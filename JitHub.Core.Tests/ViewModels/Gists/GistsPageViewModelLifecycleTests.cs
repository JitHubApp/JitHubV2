using JitHub.Core.Tests.TestSupport;
using JitHub.Core.Tests.TestSupport.Gists;
using JitHub.Core.ViewModels.Gists;
using Xunit;

namespace JitHub.Core.Tests.ViewModels.Gists;

public sealed class GistsPageViewModelLifecycleTests
{
    [Fact]
    public async Task StopAsync_CancelsAndDrainsInFlightSynchronization()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        GistsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();
        await harness.Service.SynchronizationStarted.Task.WaitAsync(AsyncTestWait.HangGuard);

        await viewModel.StopAsync().WaitAsync(AsyncTestWait.HangGuard);

        Assert.True(harness.Service.SynchronizationCancellationObserved);
        Assert.Equal(1, harness.Service.DrainCalls);
        Assert.False(viewModel.IsLoading);
        Assert.False(viewModel.IsLoadingMore);
        Assert.False(viewModel.IsDetailLoading);
        Assert.False(viewModel.IsFullFileLoading);
    }

    [Fact]
    public async Task StopAndReinitialize_AfterRapidSearchReplacement_DoesNotUseDisposedTokens()
    {
        await using GistsPageHarness harness = new();
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();

        viewModel.SearchText = "a";
        viewModel.SearchText = "ab";
        viewModel.SearchText = "abc";

        await viewModel.StopAsync().WaitAsync(AsyncTestWait.HangGuard);
        await viewModel.InitializeAsync();
        await viewModel.StopAsync().WaitAsync(AsyncTestWait.HangGuard);

        Assert.Equal(2, harness.Service.DrainCalls);
    }

    [Fact]
    public async Task StopAsync_CancelsAPendingSearch()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = GistTestData.Cached(GistTestData.Library(2));
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();
        viewModel.SearchText = "gist 002";

        await viewModel.StopAsync().WaitAsync(AsyncTestWait.HangGuard);

        Assert.Equal(2, viewModel.Gists.Count);
        Assert.Empty(harness.Events("gists.filter.changed"));
    }

    [Fact]
    public async Task StopAsync_WaitsForAnOpeningThatIsStillLoading()
    {
        await using GistsPageHarness harness = new();
        harness.Service.CachedLibraryGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        GistsPageViewModel viewModel = harness.Create();
        Task opening = viewModel.InitializeAsync();
        await AsyncTestWait.UntilAsync(() => harness.Service.CachedLibraryRequests.Count == 1, "the cache to be asked");
        Assert.True(viewModel.IsLoading);

        await viewModel.StopAsync().WaitAsync(AsyncTestWait.HangGuard);

        Assert.False(viewModel.IsLoading);
        await opening.WaitAsync(AsyncTestWait.HangGuard);
        Assert.False(viewModel.IsErrorVisible);
        Assert.Empty(harness.Service.PageRequests);
        Assert.Equal(1, harness.Service.DrainCalls);
    }

    [Fact]
    public async Task StopAsync_CancelsAndWaitsForAFullFileLoad()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = GistTestData.Cached([GistTestData.Gist("one", "Large", truncated: true)]);
        harness.Service.CachedDetailIsFresh = true;
        harness.Service.RawCancellationGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        GistsPageViewModel viewModel = await harness.OpenWithSelectionAsync("one");
        Task load = viewModel.LoadFullFileCommand.ExecuteAsync(null);
        await harness.Service.RawRefreshStarted.Task.WaitAsync(AsyncTestWait.HangGuard);

        Task stopping = viewModel.StopAsync();
        await harness.Service.RawRefreshCancelled.Task.WaitAsync(AsyncTestWait.HangGuard);
        Assert.False(stopping.IsCompleted);
        harness.Service.RawCancellationGate.TrySetResult();
        await stopping.WaitAsync(AsyncTestWait.HangGuard);

        Assert.True(load.IsCompleted);
        Assert.False(viewModel.IsFullFileLoading);
    }

    [Fact]
    public async Task StopAsync_ClearsEveryBusyFlag()
    {
        await using GistsPageHarness harness = new();
        GistsPageViewModel viewModel = harness.Create();
        viewModel.IsLoading = true;
        viewModel.IsLoadingMore = true;
        viewModel.IsDetailLoading = true;
        viewModel.IsFullFileLoading = true;
        viewModel.IsMutating = true;

        await viewModel.StopAsync().WaitAsync(AsyncTestWait.HangGuard);

        Assert.False(viewModel.IsLoading);
        Assert.False(viewModel.IsLoadingMore);
        Assert.False(viewModel.IsDetailLoading);
        Assert.False(viewModel.IsFullFileLoading);
        Assert.False(viewModel.IsMutating);
        Assert.Equal(1, harness.Service.DrainCalls);
    }

    [Fact]
    public async Task Reinitialize_AfterStop_SynchronizesAgain()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();
        await viewModel.StopAsync();

        await viewModel.InitializeAsync();

        Assert.Equal(2, harness.Service.CachedLibraryRequests.Count);
        Assert.Equal(2, harness.Events("gists.opened").Length);
        await AsyncTestWait.UntilAsync(() => viewModel.IsLoadingMore, "synchronization to restart");
    }

    [Fact]
    public async Task Dispose_CancelsBackgroundWork()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();
        await harness.Service.SynchronizationStarted.Task.WaitAsync(AsyncTestWait.HangGuard);

        viewModel.Dispose();

        Assert.True(harness.Service.LastSynchronizationToken.IsCancellationRequested);
        Assert.Equal(0, harness.Service.DrainCalls);
    }

    [Fact]
    public async Task DisposeAsync_StopsThePage()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();
        await harness.Service.SynchronizationStarted.Task.WaitAsync(AsyncTestWait.HangGuard);

        await viewModel.DisposeAsync();

        Assert.True(harness.Service.SynchronizationCancellationObserved);
        Assert.Equal(1, harness.Service.DrainCalls);
        Assert.False(viewModel.IsLoadingMore);
    }
}
