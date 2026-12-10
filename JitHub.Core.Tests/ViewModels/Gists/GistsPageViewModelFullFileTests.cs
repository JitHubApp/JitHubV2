using JitHub.Core.Models.GitHub.Gists;
using JitHub.Core.Services.Authentication;
using JitHub.Core.Services.Gists;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Tests.TestSupport;
using JitHub.Core.Tests.TestSupport.Gists;
using JitHub.Core.ViewModels.Gists;
using Xunit;

namespace JitHub.Core.Tests.ViewModels.Gists;

public sealed class GistsPageViewModelFullFileTests
{
    [Fact]
    public async Task FullFile_AppliesCachedContentThenVisibleFreshRefreshWithoutBlanking()
    {
        await using GistsPageHarness harness = new();
        GitHubGist gist = GistTestData.Gist("one", "Large file", truncated: true);
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = new GistCachedLibrarySnapshot([gist], 1, true, CacheState.Stale);
        harness.Service.CachedDetail = gist;
        harness.Service.FreshDetail = gist;
        harness.Service.CachedRawContent = "cached full content";
        harness.Service.FreshRawContent = new string('z', GistFileRenderPolicy.MaximumPreviewCharacters + 64);
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();
        await AsyncTestWait.UntilAsync(() => viewModel.CanLoadFullFile);

        Task load = viewModel.LoadFullFileCommand.ExecuteAsync(null);
        await harness.Service.RawRefreshStarted.Task.WaitAsync(AsyncTestWait.HangGuard);
        Assert.Equal("cached full content", viewModel.SelectedFileContent);

        harness.Service.ReleaseRawRefresh.TrySetResult();
        await load.WaitAsync(AsyncTestWait.HangGuard);

        Assert.True(viewModel.IsSelectedFilePreviewCapped);
        Assert.Equal(GistFileRenderPolicy.MaximumPreviewCharacters, viewModel.SelectedFileContent.Length);
        Assert.Equal(harness.Service.FreshRawContent, viewModel.SelectedFile!.File.Content);
    }

    [Fact]
    public async Task FullFile_AsksTheCacheThenTheNetworkForTheAccount()
    {
        await using GistsPageHarness harness = new();
        GistsPageViewModel viewModel = await OpenTruncatedAsync(harness);
        harness.Service.ReleaseRawRefresh.TrySetResult();

        await viewModel.LoadFullFileCommand.ExecuteAsync(null);

        Assert.Equal(
            [
                new GistRawFileRequest("42", GistTestData.SampleRawUrl, QueryFetchPolicy.StaleFirst, GitHubRequestPriority.Visible),
                new GistRawFileRequest("42", GistTestData.SampleRawUrl, QueryFetchPolicy.NetworkOnly, GitHubRequestPriority.BackgroundRefresh)
            ],
            harness.Service.RawFileRequests);
        Assert.Equal("fresh", viewModel.SelectedFileContent);
        RecordedTelemetryEvent loaded = Assert.Single(harness.Actions("load_full_file"));
        Assert.Equal("success", loaded.Properties["result"]);
        Assert.Null(loaded.Properties["duration_bucket"]);
    }

    [Fact]
    public async Task FullFile_WhenTheCacheIsFresh_SkipsTheNetwork()
    {
        await using GistsPageHarness harness = new();
        GistsPageViewModel viewModel = await OpenTruncatedAsync(harness);
        harness.Service.CachedRawIsFresh = true;

        await viewModel.LoadFullFileCommand.ExecuteAsync(null);

        Assert.Equal(QueryFetchPolicy.StaleFirst, Assert.Single(harness.Service.RawFileRequests).FetchPolicy);
        Assert.Equal("cached", viewModel.SelectedFileContent);
    }

    [Fact]
    public async Task FullFile_ReplacesThePartialFileEverywhere()
    {
        await using GistsPageHarness harness = new();
        GistsPageViewModel viewModel = await OpenTruncatedAsync(harness);
        harness.Service.CachedRawIsFresh = true;
        List<string?> changes = [];
        viewModel.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        await viewModel.LoadFullFileCommand.ExecuteAsync(null);

        Assert.False(viewModel.IsSelectedFileTruncated);
        Assert.Equal(string.Empty, viewModel.SelectedFileTruncationText);
        Assert.True(viewModel.CanExportSelectedFile);
        Assert.True(viewModel.CopyFileCommand.CanExecute(null));
        Assert.False(viewModel.CanLoadFullFile);
        Assert.False(viewModel.IsFullFileLoading);
        Assert.Equal(
            [
                nameof(GistsPageViewModel.CanLoadFullFile),
                nameof(GistsPageViewModel.IsFullFileLoading),
                nameof(GistsPageViewModel.SelectedFileContent),
                nameof(GistsPageViewModel.IsSelectedFileTruncated),
                nameof(GistsPageViewModel.SelectedFileTruncationText),
                nameof(GistsPageViewModel.IsSelectedFilePreviewCapped),
                nameof(GistsPageViewModel.SelectedFilePreviewStatus),
                nameof(GistsPageViewModel.CanExportSelectedFile),
                nameof(GistsPageViewModel.CanLoadFullFile),
                nameof(GistsPageViewModel.CanLoadFullFile),
                nameof(GistsPageViewModel.IsFullFileLoading)
            ],
            changes);
        GistEditorSession session = viewModel.CreateEditEditorSession()!;
        Assert.True(session.Files[0].IsContentAvailable);
        Assert.Equal("cached", session.Files[0].Content);
    }

    [Fact]
    public async Task FullFile_WhenItFails_KeepsThePartialPreview()
    {
        await using GistsPageHarness harness = new();
        GistsPageViewModel viewModel = await OpenTruncatedAsync(harness);
        harness.Service.FailRawFile = true;

        await viewModel.LoadFullFileCommand.ExecuteAsync(null);

        Assert.True(viewModel.IsErrorVisible);
        Assert.Equal("The full Gist file could not be loaded. The partial preview remains visible.", viewModel.ErrorMessage);
        Assert.Equal("partial", viewModel.SelectedFileContent);
        Assert.True(viewModel.IsSelectedFileTruncated);
        Assert.False(viewModel.IsFullFileLoading);
        Assert.True(viewModel.CanLoadFullFile);
        Assert.Equal("error", Assert.Single(harness.Actions("load_full_file")).Properties["result"]);
    }

    [Fact]
    public async Task FullFile_ClearsAnEarlierError()
    {
        await using GistsPageHarness harness = new();
        GistsPageViewModel viewModel = await OpenTruncatedAsync(harness);
        harness.Service.CachedRawIsFresh = true;
        viewModel.ReportActionError("Copy failed.", "copy_link");

        await viewModel.LoadFullFileCommand.ExecuteAsync(null);

        Assert.False(viewModel.IsErrorVisible);
    }

    [Fact]
    public async Task FullFile_WhenSignedOut_DoesNothing()
    {
        await using GistsPageHarness harness = new();
        GistsPageViewModel viewModel = await OpenTruncatedAsync(harness);
        harness.Auth.Token = static _ => null;

        await viewModel.LoadFullFileCommand.ExecuteAsync(null);

        Assert.Empty(harness.Service.RawFileRequests);
        Assert.False(viewModel.IsFullFileLoading);
        Assert.Empty(harness.Actions("load_full_file"));
    }

    [Fact]
    public async Task FullFile_ForTheCompleteFile_DoesNothing()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = GistTestData.Cached([GistTestData.Gist("one", "Small file")]);
        harness.Service.CachedDetailIsFresh = true;
        GistsPageViewModel viewModel = await harness.OpenWithSelectionAsync("one");

        await viewModel.LoadFullFileCommand.ExecuteAsync(null);

        Assert.Empty(harness.Service.RawFileRequests);
    }

    [Fact]
    public async Task FullFile_WhenTheFileChangesDuringTheLoad_StaysLoading()
    {
        await using GistsPageHarness harness = new();
        GitHubGist gist = GistTestData.GistWithFiles(
            "one",
            "Two large files",
            GistTestData.File("a.log", "partial a", truncated: true, rawUrl: "https://example.test/a.log"),
            GistTestData.File("b.log", "partial b", truncated: true, rawUrl: "https://example.test/b.log"));
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = GistTestData.Cached([gist]);
        harness.Service.CachedDetailIsFresh = true;
        harness.Service.RawCancellationGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        GistsPageViewModel viewModel = await harness.OpenWithSelectionAsync("one");
        Task load = viewModel.LoadFullFileCommand.ExecuteAsync(null);
        await harness.Service.RawRefreshStarted.Task.WaitAsync(AsyncTestWait.HangGuard);

        viewModel.SelectedFile = viewModel.Files[1];
        await harness.Service.RawRefreshCancelled.Task.WaitAsync(AsyncTestWait.HangGuard);
        harness.Service.RawCancellationGate.TrySetResult();
        await AsyncTestWait.UntilAsync(() => load.IsCompleted, "the cancelled load to end");

        // Pins a bug: when the cancelled load ends after the file change, as it does on the UI
        // thread, it leaves IsFullFileLoading on, so the newly selected partial file can't load
        // until the page stops. It needs its own fix.
        Assert.True(viewModel.IsFullFileLoading);
        Assert.False(viewModel.CanLoadFullFile);
        Assert.False(viewModel.IsErrorVisible);
        Assert.Equal("partial b", viewModel.SelectedFileContent);
        Assert.Equal("cached", viewModel.Files[0].ContentText);
        Assert.Empty(harness.Actions("load_full_file"));
    }

    [Fact]
    public async Task FullFile_UsesThePublicPartitionForThePublicToken()
    {
        await using GistsPageHarness harness = new();
        harness.Auth.AuthenticatedUser = null;
        harness.Accounts.UserId = 0;
        harness.Auth.Token = static _ => GitHubAuthenticationConstants.PublicAccessToken;
        GistsPageViewModel viewModel = await OpenTruncatedAsync(harness);
        harness.Service.CachedRawIsFresh = true;

        await viewModel.LoadFullFileCommand.ExecuteAsync(null);

        Assert.Equal("public", Assert.Single(harness.Service.RawFileRequests).UserId);
    }

    private static async Task<GistsPageViewModel> OpenTruncatedAsync(GistsPageHarness harness)
    {
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = GistTestData.Cached([GistTestData.Gist("one", "Large file", truncated: true)]);
        harness.Service.CachedDetailIsFresh = true;
        GistsPageViewModel viewModel = await harness.OpenWithSelectionAsync("one");
        Assert.True(viewModel.CanLoadFullFile);
        Assert.True(viewModel.Files.Single().IsTruncated);
        return viewModel;
    }
}
