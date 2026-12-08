using System.Collections.Concurrent;
using JitHub.Core.Models.GitHub.Gists;
using JitHub.Core.Services.Gists;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Tests.TestSupport;
using JitHub.Core.Tests.TestSupport.Gists;
using JitHub.Core.ViewModels.Gists;
using Xunit;

namespace JitHub.Core.Tests.ViewModels.Gists;

public sealed class GistsPageViewModelSelectionTests
{
    [Fact]
    public async Task NewViewModel_ShowsNoSelection()
    {
        await using GistsPageHarness harness = new();
        GistsPageViewModel viewModel = harness.Create();

        Assert.Null(viewModel.SelectedGistItem);
        Assert.False(viewModel.HasSelection);
        Assert.Equal("Select a gist", viewModel.SelectedTitle);
        Assert.Equal("No description", viewModel.SelectedDescription);
        Assert.Equal(string.Empty, viewModel.SelectedVisibilityText);
        Assert.Equal(string.Empty, viewModel.SelectedUpdatedText);
        Assert.Equal(string.Empty, viewModel.SelectedFileContent);
        Assert.Equal(string.Empty, viewModel.SelectedFileMeta);
        Assert.False(viewModel.IsSelectedFileTruncated);
        Assert.Equal(string.Empty, viewModel.SelectedFileTruncationText);
        Assert.False(viewModel.IsSelectedFilePreviewCapped);
        Assert.Equal(string.Empty, viewModel.SelectedFilePreviewStatus);
        Assert.False(viewModel.CanExportSelectedFile);
        Assert.False(viewModel.CanLoadFullFile);
        Assert.True(viewModel.IsEmpty);
        Assert.Equal(string.Empty, viewModel.SearchText);
        Assert.Equal(GistVisibilityFilter.All, viewModel.VisibilityFilter);
        Assert.Equal(GistLibrarySort.RecentlyUpdated, viewModel.Sort);
        Assert.True(viewModel.NewGistCommand.CanExecute(null));
        Assert.False(viewModel.EditGistCommand.CanExecute(null));
        Assert.False(viewModel.DeleteGistCommand.CanExecute(null));
        Assert.False(viewModel.CopyLinkCommand.CanExecute(null));
        Assert.False(viewModel.ShareCommand.CanExecute(null));
        Assert.False(viewModel.CopyFileCommand.CanExecute(null));
        Assert.False(viewModel.SaveFileCommand.CanExecute(null));
        Assert.False(viewModel.LoadFullFileCommand.CanExecute(null));
        Assert.Null(viewModel.CreateEditEditorSession());
    }

    [Fact]
    public async Task Selection_ShowsTheGistAndItsFiles()
    {
        await using GistsPageHarness harness = new();
        GitHubGist gist = GistTestData.GistWithFiles(
            "one",
            "Notes",
            GistTestData.File("b.cs", "class B {}", "C#", 10),
            GistTestData.File("A.md", "# A", "Markdown", 3));
        gist.Public = false;
        harness.Service.CachedLibrary = GistTestData.Cached([gist]);
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedDetailIsFresh = true;

        GistsPageViewModel viewModel = await harness.OpenWithSelectionAsync("one");

        Assert.True(viewModel.HasSelection);
        Assert.Equal("Notes", viewModel.SelectedTitle);
        Assert.Equal("Notes", viewModel.SelectedDescription);
        Assert.Equal("Secret", viewModel.SelectedVisibilityText);
        Assert.Equal(viewModel.SelectedGistItem!.UpdatedText, viewModel.SelectedUpdatedText);
        Assert.Equal(["A.md", "b.cs"], viewModel.Files.Select(static file => file.StableKey));
        Assert.Same(viewModel.Files[0], viewModel.SelectedFile);
        Assert.Equal("# A", viewModel.SelectedFileContent);
        Assert.Equal("Markdown  3 B", viewModel.SelectedFileMeta);
        Assert.True(viewModel.CanExportSelectedFile);
        Assert.False(viewModel.CanLoadFullFile);
        Assert.True(viewModel.EditGistCommand.CanExecute(null));
        Assert.True(viewModel.DeleteGistCommand.CanExecute(null));
        Assert.True(viewModel.CopyLinkCommand.CanExecute(null));
        Assert.True(viewModel.ShareCommand.CanExecute(null));
        Assert.True(viewModel.CopyFileCommand.CanExecute(null));
        Assert.True(viewModel.SaveFileCommand.CanExecute(null));
        Assert.Equal("Notes", viewModel.CreateEditEditorSession()!.Description);
    }

    [Fact]
    public async Task SelectedDescription_WhenBlank_SaysNoDescription()
    {
        await using GistsPageHarness harness = new();
        harness.Service.CachedLibrary = GistTestData.Cached([GistTestData.Gist("one", "  ")]);
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedDetailIsFresh = true;

        GistsPageViewModel viewModel = await harness.OpenWithSelectionAsync("one");

        Assert.Equal("sample.txt", viewModel.SelectedTitle);
        Assert.Equal("No description", viewModel.SelectedDescription);
    }

    [Fact]
    public async Task Commands_AskThePageToAct()
    {
        await using GistsPageHarness harness = new();
        harness.Service.CachedLibrary = GistTestData.Cached([GistTestData.Gist("one", "Notes")]);
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedDetailIsFresh = true;
        GistsPageViewModel viewModel = await harness.OpenWithSelectionAsync("one");
        List<string> requests = [];
        viewModel.NewGistRequested += (sender, _) => requests.Add(Describe("new", sender, viewModel));
        viewModel.EditGistRequested += (sender, _) => requests.Add(Describe("edit", sender, viewModel));
        viewModel.DeleteGistRequested += (sender, _) => requests.Add(Describe("delete", sender, viewModel));
        viewModel.CopyRequested += (sender, _) => requests.Add(Describe("copy", sender, viewModel));
        viewModel.ShareRequested += (sender, _) => requests.Add(Describe("share", sender, viewModel));
        viewModel.CopyFileRequested += (sender, _) => requests.Add(Describe("copy file", sender, viewModel));
        viewModel.SaveFileRequested += (sender, _) => requests.Add(Describe("save file", sender, viewModel));

        viewModel.NewGistCommand.Execute(null);
        viewModel.EditGistCommand.Execute(null);
        viewModel.DeleteGistCommand.Execute(null);
        viewModel.CopyLinkCommand.Execute(null);
        viewModel.ShareCommand.Execute(null);
        viewModel.CopyFileCommand.Execute(null);
        viewModel.SaveFileCommand.Execute(null);

        Assert.Equal(["new", "edit", "delete", "copy", "share", "copy file", "save file"], requests);
    }

    [Fact]
    public async Task EditAndDelete_WaitWhileAChangeIsSaving()
    {
        await using GistsPageHarness harness = new();
        harness.Service.CachedLibrary = GistTestData.Cached([GistTestData.Gist("one", "Notes")]);
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedDetailIsFresh = true;
        GistsPageViewModel viewModel = await harness.OpenWithSelectionAsync("one");
        int editChanges = 0;
        int deleteChanges = 0;
        int copyChanges = 0;
        viewModel.EditGistCommand.CanExecuteChanged += (_, _) => editChanges++;
        viewModel.DeleteGistCommand.CanExecuteChanged += (_, _) => deleteChanges++;
        viewModel.CopyLinkCommand.CanExecuteChanged += (_, _) => copyChanges++;

        viewModel.IsMutating = true;

        Assert.False(viewModel.EditGistCommand.CanExecute(null));
        Assert.False(viewModel.DeleteGistCommand.CanExecute(null));
        Assert.True(viewModel.CopyLinkCommand.CanExecute(null));
        Assert.True(viewModel.ShareCommand.CanExecute(null));
        Assert.Equal(1, editChanges);
        Assert.Equal(1, deleteChanges);
        Assert.Equal(1, copyChanges);

        viewModel.IsMutating = false;
        viewModel.IsDetailLoading = true;

        Assert.False(viewModel.EditGistCommand.CanExecute(null));
        Assert.True(viewModel.DeleteGistCommand.CanExecute(null));
        Assert.Equal(3, editChanges);
    }

    [Fact]
    public async Task SelectingAGist_LoadsItsDetailBeforeRaisingTheSelection()
    {
        await using GistsPageHarness harness = new();
        harness.Service.CachedLibrary = GistTestData.Cached(GistTestData.Library(2));
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedDetailIsFresh = true;
        GistsPageViewModel viewModel = await harness.OpenWithSelectionAsync("gist-001");
        List<string?> changes = [];
        viewModel.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        viewModel.SelectedGistItem = viewModel.Gists[1];

        Assert.Equal(
            [
                nameof(GistsPageViewModel.SelectedTitle),
                nameof(GistsPageViewModel.SelectedDescription),
                nameof(GistsPageViewModel.SelectedVisibilityText),
                nameof(GistsPageViewModel.SelectedUpdatedText),
                nameof(GistsPageViewModel.SelectedTitle),
                nameof(GistsPageViewModel.SelectedDescription),
                nameof(GistsPageViewModel.SelectedVisibilityText),
                nameof(GistsPageViewModel.SelectedUpdatedText),
                nameof(GistsPageViewModel.IsDetailLoading),
                nameof(GistsPageViewModel.SelectedTitle),
                nameof(GistsPageViewModel.SelectedDescription),
                nameof(GistsPageViewModel.SelectedVisibilityText),
                nameof(GistsPageViewModel.SelectedUpdatedText),
                nameof(GistsPageViewModel.IsDetailLoading),
                nameof(GistsPageViewModel.SelectedGistItem)
            ],
            changes);
    }

    [Fact]
    public async Task ClearingTheSelection_ClearsTheFiles()
    {
        await using GistsPageHarness harness = new();
        harness.Service.CachedLibrary = GistTestData.Cached([GistTestData.Gist("one", "Notes")]);
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedDetailIsFresh = true;
        GistsPageViewModel viewModel = await harness.OpenWithSelectionAsync("one");
        List<string?> changes = [];
        viewModel.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        viewModel.SelectedGistItem = null;

        Assert.False(viewModel.HasSelection);
        Assert.Empty(viewModel.Files);
        Assert.Null(viewModel.SelectedFile);
        Assert.Equal("Select a gist", viewModel.SelectedTitle);
        Assert.False(viewModel.EditGistCommand.CanExecute(null));
        Assert.False(viewModel.CopyFileCommand.CanExecute(null));
        Assert.Equal(
            [
                nameof(GistsPageViewModel.HasSelection),
                nameof(GistsPageViewModel.SelectedTitle),
                nameof(GistsPageViewModel.SelectedDescription),
                nameof(GistsPageViewModel.SelectedVisibilityText),
                nameof(GistsPageViewModel.SelectedUpdatedText),
                nameof(GistsPageViewModel.SelectedFileContent),
                nameof(GistsPageViewModel.SelectedFileMeta),
                nameof(GistsPageViewModel.IsSelectedFileTruncated),
                nameof(GistsPageViewModel.SelectedFileTruncationText),
                nameof(GistsPageViewModel.IsSelectedFilePreviewCapped),
                nameof(GistsPageViewModel.SelectedFilePreviewStatus),
                nameof(GistsPageViewModel.CanExportSelectedFile),
                nameof(GistsPageViewModel.CanLoadFullFile),
                nameof(GistsPageViewModel.SelectedFile),
                nameof(GistsPageViewModel.SelectedGistItem)
            ],
            changes);
    }

    [Fact]
    public async Task SelectedDetail_AppliesStaleValueThenGenerationGuardedFreshValue()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = new GistCachedLibrarySnapshot([GistTestData.Gist("one", "List value")], 1, true, CacheState.Stale);
        harness.Service.CachedDetail = GistTestData.Gist("one", "Cached detail");
        harness.Service.FreshDetail = GistTestData.Gist("one", "Fresh detail");
        GistsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();
        await harness.Service.DetailRefreshStarted.Task.WaitAsync(AsyncTestWait.HangGuard);
        Assert.Equal("Cached detail", viewModel.SelectedDescription);

        harness.Service.ReleaseDetailRefresh.TrySetResult();
        await AsyncTestWait.UntilAsync(() => viewModel.SelectedDescription == "Fresh detail");

        Assert.Equal("Fresh detail", viewModel.SelectedDescription);
        Assert.Equal("Fresh detail", viewModel.SelectedGistItem!.Title);
    }

    [Fact]
    public async Task SelectedDetail_AsksTheCacheThenTheNetwork()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = GistTestData.Cached([GistTestData.Gist("one", "Notes")]);
        harness.Service.ReleaseDetailRefresh.TrySetResult();
        GistsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();
        await AsyncTestWait.UntilAsync(() => harness.Actions("detail_selection").Length > 0, "the detail to load");

        Assert.Equal(
            [
                new GistDetailRequest("42", "one", QueryFetchPolicy.StaleFirst, GitHubRequestPriority.Visible),
                new GistDetailRequest("42", "one", QueryFetchPolicy.NetworkOnly, GitHubRequestPriority.BackgroundRefresh)
            ],
            harness.Service.DetailRequests);
        RecordedTelemetryEvent loaded = Assert.Single(harness.Actions("detail_selection"));
        Assert.Equal("success", loaded.Properties["result"]);
        Assert.False(string.IsNullOrWhiteSpace(loaded.Properties["duration_bucket"]));
        Assert.False(viewModel.IsDetailLoading);
    }

    [Fact]
    public async Task SelectedDetail_WhenTheCacheIsFresh_SkipsTheNetwork()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = GistTestData.Cached([GistTestData.Gist("one", "Notes")]);
        harness.Service.CachedDetailIsFresh = true;
        GistsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();
        await AsyncTestWait.UntilAsync(() => harness.Actions("detail_selection").Length > 0, "the detail to load");

        Assert.Equal(QueryFetchPolicy.StaleFirst, Assert.Single(harness.Service.DetailRequests).FetchPolicy);
    }

    [Fact]
    public async Task SelectedDetail_ShowsLoadingOnlyUntilTheCachedDetail()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = GistTestData.Cached(GistTestData.Library(2));
        GistsPageViewModel viewModel = await harness.OpenWithSelectionAsync("gist-001");
        List<bool> loading = [];
        bool editableWhileLoading = true;
        viewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(GistsPageViewModel.IsDetailLoading))
            {
                loading.Add(viewModel.IsDetailLoading);
                editableWhileLoading &= !viewModel.IsDetailLoading || viewModel.EditGistCommand.CanExecute(null);
            }
        };

        viewModel.SelectedGistItem = viewModel.Gists[1];

        Assert.Equal([true, false], loading);
        Assert.False(editableWhileLoading);
        Assert.False(viewModel.IsDetailLoading);
    }

    [Fact]
    public async Task SelectedDetail_WhenItFails_KeepsTheSavedDetail()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = GistTestData.Cached([GistTestData.Gist("one", "Saved")]);
        harness.Service.FailDetail = true;

        GistsPageViewModel viewModel = await harness.OpenWithSelectionAsync("one");

        Assert.True(viewModel.IsErrorVisible);
        Assert.Equal("Showing saved gist details. The latest files are temporarily unavailable.", viewModel.ErrorMessage);
        Assert.Equal("Saved", viewModel.SelectedDescription);
        Assert.Single(viewModel.Files);
        Assert.False(viewModel.IsDetailLoading);
        RecordedTelemetryEvent failed = Assert.Single(harness.Actions("detail_selection"));
        Assert.Equal("error", failed.Properties["result"]);
        Assert.False(string.IsNullOrWhiteSpace(failed.Properties["duration_bucket"]));
    }

    [Fact]
    public async Task SelectedDetail_ClearsAnEarlierError()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = GistTestData.Cached(GistTestData.Library(2));
        harness.Service.CachedDetailIsFresh = true;
        GistsPageViewModel viewModel = await harness.OpenWithSelectionAsync("gist-001");
        viewModel.ReportActionError("Copy failed.", "copy_link");

        viewModel.SelectedGistItem = viewModel.Gists[1];

        Assert.False(viewModel.IsErrorVisible);
    }

    [Fact]
    public async Task SelectedDetail_KeepsTheSelectedFileByName()
    {
        await using GistsPageHarness harness = new();
        GitHubGist listed = GistTestData.GistWithFiles("one", "Notes", GistTestData.File("a.txt", "a"), GistTestData.File("b.txt", "b"));
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = GistTestData.Cached([listed]);
        harness.Service.FreshDetail = GistTestData.GistWithFiles("one", "Notes", GistTestData.File("a.txt", "a2"), GistTestData.File("b.txt", "b2"));
        GistsPageViewModel viewModel = await harness.OpenWithSelectionAsync("one");
        GistFileViewItem second = viewModel.Files[1];
        viewModel.SelectedFile = second;

        harness.Service.ReleaseDetailRefresh.TrySetResult();
        await AsyncTestWait.UntilAsync(() => viewModel.SelectedFileContent == "b2", "the fresh file to show");

        Assert.Same(second, viewModel.SelectedFile);
        Assert.Equal("a2", viewModel.Files[0].ContentText);
    }

    [Fact]
    public async Task SelectedDetail_UpdatingTheSelectedFileInPlace_DoesNotRaiseItsContent()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = GistTestData.Cached([GistTestData.GistWithFiles("one", "Notes", GistTestData.File("a.txt", "a"))]);
        harness.Service.FreshDetail = GistTestData.GistWithFiles("one", "Notes", GistTestData.File("a.txt", "a2"));
        GistsPageViewModel viewModel = await harness.OpenWithSelectionAsync("one");
        GistFileViewItem selected = viewModel.SelectedFile!;
        ConcurrentQueue<string?> changes = new();
        viewModel.PropertyChanged += (_, args) => changes.Enqueue(args.PropertyName);

        harness.Service.ReleaseDetailRefresh.TrySetResult();
        await AsyncTestWait.UntilAsync(() => harness.Actions("detail_selection").Length > 0, "the fresh detail to finish");

        // Pins a bug: the page binds its preview to SelectedFileContent, which now reads "a2",
        // but no change is raised for it, so the preview keeps showing "a" until another file
        // is selected. It needs its own fix.
        Assert.Same(selected, viewModel.SelectedFile);
        Assert.Equal("a2", viewModel.SelectedFileContent);
        Assert.Contains(nameof(GistsPageViewModel.SelectedTitle), changes);
        Assert.DoesNotContain(nameof(GistsPageViewModel.SelectedFileContent), changes);
    }

    [Fact]
    public async Task SelectedDetail_WhenTheSelectedFileIsGone_SelectsTheFirstFile()
    {
        await using GistsPageHarness harness = new();
        GitHubGist listed = GistTestData.GistWithFiles("one", "Notes", GistTestData.File("a.txt", "a"), GistTestData.File("b.txt", "b"));
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = GistTestData.Cached([listed]);
        harness.Service.FreshDetail = GistTestData.GistWithFiles("one", "Notes", GistTestData.File("a.txt", "a"), GistTestData.File("c.txt", "c"));
        GistsPageViewModel viewModel = await harness.OpenWithSelectionAsync("one");
        viewModel.SelectedFile = viewModel.Files[1];

        harness.Service.ReleaseDetailRefresh.TrySetResult();
        await AsyncTestWait.UntilAsync(() => viewModel.Files.Any(static file => file.StableKey == "c.txt"), "the fresh files to show");

        Assert.Equal(["a.txt", "c.txt"], viewModel.Files.Select(static file => file.StableKey));
        Assert.Same(viewModel.Files[0], viewModel.SelectedFile);
    }

    [Fact]
    public async Task SelectedDetail_ForAnotherGist_IsIgnored()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = GistTestData.Cached(GistTestData.Library(2));
        harness.Service.FreshDetail = GistTestData.Gist("gist-001", "Fresh first");
        GistsPageViewModel viewModel = await harness.OpenWithSelectionAsync("gist-001");
        viewModel.SelectedGistItem = viewModel.Gists[1];
        await harness.Service.DetailRefreshCancelled.Task.WaitAsync(AsyncTestWait.HangGuard);

        harness.Service.ReleaseDetailRefresh.TrySetResult();
        await AsyncTestWait.UntilAsync(() => harness.Actions("detail_selection").Length > 0, "the second detail to finish");

        Assert.Equal("Gist 002", viewModel.SelectedDescription);
        Assert.Equal("Gist 001", viewModel.Gists[0].Title);
    }

    [Fact]
    public async Task SelectingAnotherFile_ShowsItsContent()
    {
        await using GistsPageHarness harness = new();
        GitHubGist gist = GistTestData.GistWithFiles(
            "one",
            "Notes",
            GistTestData.File("a.txt", "a", "Text", 1),
            GistTestData.File("b.log", "partial", "Log", 5000, truncated: true, rawUrl: "https://example.test/b.log"));
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = GistTestData.Cached([gist]);
        harness.Service.CachedDetailIsFresh = true;
        GistsPageViewModel viewModel = await harness.OpenWithSelectionAsync("one");
        List<string?> changes = [];
        viewModel.PropertyChanged += (_, args) => changes.Add(args.PropertyName);
        int copyFileChanges = 0;
        int loadChanges = 0;
        viewModel.CopyFileCommand.CanExecuteChanged += (_, _) => copyFileChanges++;
        viewModel.LoadFullFileCommand.CanExecuteChanged += (_, _) => loadChanges++;

        viewModel.SelectedFile = viewModel.Files[1];

        Assert.Equal("partial", viewModel.SelectedFileContent);
        Assert.Equal($"Log  {viewModel.Files[1].SizeText}", viewModel.SelectedFileMeta);
        Assert.True(viewModel.IsSelectedFileTruncated);
        Assert.Equal("This preview is incomplete. Load the full file to inspect all content.", viewModel.SelectedFileTruncationText);
        Assert.False(viewModel.CanExportSelectedFile);
        Assert.False(viewModel.CopyFileCommand.CanExecute(null));
        Assert.False(viewModel.SaveFileCommand.CanExecute(null));
        Assert.True(viewModel.CanLoadFullFile);
        Assert.True(viewModel.LoadFullFileCommand.CanExecute(null));
        Assert.Equal(1, copyFileChanges);
        Assert.Equal(1, loadChanges);
        Assert.Equal(
            [
                nameof(GistsPageViewModel.SelectedFileContent),
                nameof(GistsPageViewModel.SelectedFileMeta),
                nameof(GistsPageViewModel.IsSelectedFileTruncated),
                nameof(GistsPageViewModel.SelectedFileTruncationText),
                nameof(GistsPageViewModel.IsSelectedFilePreviewCapped),
                nameof(GistsPageViewModel.SelectedFilePreviewStatus),
                nameof(GistsPageViewModel.CanExportSelectedFile),
                nameof(GistsPageViewModel.CanLoadFullFile),
                nameof(GistsPageViewModel.SelectedFile)
            ],
            changes);
    }

    private static string Describe(string action, object? sender, GistsPageViewModel viewModel) =>
        ReferenceEquals(sender, viewModel) ? action : $"{action} from another sender";
}
