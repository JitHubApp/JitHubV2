using JitHub.Core.Models.GitHub.Gists;
using JitHub.Core.Models.GitHub.Users;
using JitHub.Core.Services.Authentication;
using JitHub.Core.Services.Gists;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.Telemetry;
using JitHub.Core.Tests.TestSupport;
using JitHub.Core.Tests.TestSupport.Gists;
using JitHub.Core.ViewModels.Gists;
using Xunit;

namespace JitHub.Core.Tests.ViewModels.Gists;

public sealed class GistsPageViewModelLoadTests
{
    [Fact]
    public async Task Initialize_SignedOut_AsksToSignIn()
    {
        await using GistsPageHarness harness = new();
        harness.Auth.Token = static _ => null;
        GistsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();

        Assert.True(viewModel.IsErrorVisible);
        Assert.Equal("Sign in to view and manage gists.", viewModel.ErrorMessage);
        Assert.True(viewModel.IsEmpty);
        Assert.False(viewModel.IsLoading);
        Assert.Null(viewModel.ActiveAccountPartition);
        Assert.Empty(harness.Service.CachedLibraryRequests);
        Assert.Empty(harness.Telemetry.Events);
    }

    [Fact]
    public async Task Initialize_AfterASignedOutStart_DoesNothingUntilStopped()
    {
        await using GistsPageHarness harness = new();
        harness.Auth.Token = static _ => null;
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();

        harness.Auth.Token = static _ => "token";
        await viewModel.InitializeAsync();

        Assert.Empty(harness.Service.CachedLibraryRequests);
        Assert.Equal("Sign in to view and manage gists.", viewModel.ErrorMessage);
    }

    [Fact]
    public async Task Initialize_WithoutASavedAccount_IsSignedOut()
    {
        await using GistsPageHarness harness = new();
        harness.Auth.AuthenticatedUser = null;
        harness.Accounts.UserId = 0;
        GistsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();

        Assert.Equal("Sign in to view and manage gists.", viewModel.ErrorMessage);
        Assert.Empty(harness.Auth.TokenRequests);
        Assert.Empty(harness.Service.CachedLibraryRequests);
    }

    [Fact]
    public async Task Initialize_RefreshesTheSignedInUsersToken()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        GistsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();

        Assert.Equal([42L], harness.Auth.TokenRequests);
        Assert.Equal(["42"], harness.Service.CachedLibraryRequests);
        Assert.Equal("42", viewModel.ActiveAccountPartition);
    }

    [Fact]
    public async Task Initialize_WithoutAnAuthenticatedUser_UsesTheSavedAccount()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Auth.AuthenticatedUser = null;
        harness.Accounts.UserId = 77;
        GistsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();

        Assert.Equal([77L], harness.Auth.TokenRequests);
        Assert.Equal(["77"], harness.Service.CachedLibraryRequests);
        Assert.Equal("77", viewModel.ActiveAccountPartition);
    }

    [Fact]
    public async Task Initialize_WithThePublicToken_UsesThePublicPartition()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Auth.AuthenticatedUser = null;
        harness.Accounts.UserId = 0;
        harness.Auth.Token = static _ => GitHubAuthenticationConstants.PublicAccessToken;
        GistsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();
        await harness.Service.SynchronizationStarted.Task.WaitAsync(AsyncTestWait.HangGuard);

        Assert.Empty(harness.Auth.TokenRequests);
        Assert.Equal(["public"], harness.Service.CachedLibraryRequests);
        Assert.Equal("public", viewModel.ActiveAccountPartition);
        Assert.All(harness.Service.PageRequests, static request => Assert.Equal("public", request.UserId));
    }

    [Fact]
    public async Task Initialize_TwiceWithoutStopping_LoadsOnce()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        GistsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();
        await viewModel.InitializeAsync();

        Assert.Single(harness.Service.CachedLibraryRequests);
        Assert.Single(harness.Events("gists.opened"));
    }

    [Fact]
    public async Task Initialize_ReportsThatThePageOpenedFromTheShell()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        GistsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();

        RecordedTelemetryEvent opened = harness.Telemetry.Events[0];
        Assert.Equal("gists.opened", opened.Name);
        Assert.Equal("shell", Assert.Single(opened.Properties).Value);
        Assert.True(opened.Properties.ContainsKey("source"));
    }

    [Fact]
    public async Task Initialize_RestoresCompleteCachedLibraryBeforeBackgroundSynchronization()
    {
        await using GistsPageHarness harness = new();
        GitHubGist first = GistTestData.Gist("one", "Cached one");
        GitHubGist second = GistTestData.Gist("two", "Cached two");
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = new GistCachedLibrarySnapshot([first, second], 2, true, CacheState.Stale);
        GistsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();

        Assert.Equal(2, viewModel.Gists.Count);
        Assert.Contains(viewModel.Gists, static gist => gist.StableKey == "one");
        Assert.Contains(viewModel.Gists, static gist => gist.StableKey == "two");
    }

    [Fact]
    public async Task Initialize_WithCachedRows_ShowsThemNewestFirstAndSelectsTheFirst()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        GitHubGist[] library = GistTestData.Library(3);
        harness.Service.CachedLibrary = GistTestData.Cached([library[2], library[0], library[1]], cacheState: CacheState.Stale);
        GistsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();

        Assert.Equal(["gist-001", "gist-002", "gist-003"], viewModel.Gists.Select(static row => row.StableKey));
        Assert.Same(viewModel.Gists[0], viewModel.SelectedGistItem);
        Assert.False(viewModel.IsLoading);
        Assert.False(viewModel.IsEmpty);
        Assert.DoesNotContain(harness.Service.PageRequests, static request => request.FetchPolicy != QueryFetchPolicy.NetworkOnly);
        RecordedTelemetryEvent loaded = Assert.Single(harness.Events("gists.list.loaded"));
        Assert.Equal("Stale", loaded.Properties["cache_state"]);
        Assert.Equal("success", loaded.Properties["result"]);
        Assert.Equal(TelemetryTaxonomy.CountBucket(3), loaded.Properties["count_bucket"]);
        Assert.Equal("cached_first", loaded.Properties["phase"]);
        Assert.False(string.IsNullOrWhiteSpace(loaded.Properties["duration_bucket"]));
    }

    [Fact]
    public async Task Initialize_WithoutRows_ShowsLoadingUntilTheCacheAnswers()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = GistTestData.Cached(GistTestData.Library(1));
        GistsPageViewModel viewModel = harness.Create();
        List<bool> loading = [];
        viewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(GistsPageViewModel.IsLoading))
            {
                loading.Add(viewModel.IsLoading);
            }
        };

        await viewModel.InitializeAsync();

        Assert.Equal([true, false], loading);
    }

    [Fact]
    public async Task Initialize_WithAnEmptyCache_LoadsTheFirstPage()
    {
        await using GistsPageHarness harness = new();
        harness.Service.SynchronizationItems = GistTestData.Library(2);
        harness.Service.FirstPageCacheState = CacheState.Stale;
        harness.Service.BlockSynchronization = true;
        GistsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();

        Assert.Equal(["gist-001", "gist-002"], viewModel.Gists.Select(static row => row.StableKey));
        GistPageRequest first = harness.Service.PageRequests[0];
        Assert.Equal(new GistPageRequest("42", 1, GistsPageHarness.PageSize, QueryFetchPolicy.StaleFirst, GitHubRequestPriority.Visible), first);
        RecordedTelemetryEvent loaded = Assert.Single(harness.Events("gists.list.loaded"));
        Assert.Equal("Stale", loaded.Properties["cache_state"]);
        Assert.Equal("cached_first", loaded.Properties["phase"]);
        Assert.Equal(TelemetryTaxonomy.CountBucket(2), loaded.Properties["count_bucket"]);
    }

    [Fact]
    public async Task Initialize_WithAnEmptyCacheAndNoGists_ShowsTheEmptyState()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        GistsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();

        Assert.Empty(viewModel.Gists);
        Assert.True(viewModel.IsEmpty);
        Assert.False(viewModel.IsErrorVisible);
        Assert.Null(viewModel.SelectedGistItem);
        Assert.False(viewModel.HasSelection);
    }

    [Fact]
    public async Task Initialize_StartsBackgroundSynchronizationAfterTheCachedRows()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = GistTestData.Cached(GistTestData.Library(1));
        GistsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();
        await harness.Service.SynchronizationStarted.Task.WaitAsync(AsyncTestWait.HangGuard);

        Assert.True(viewModel.IsLoadingMore);
        GistPageRequest request = Assert.Single(harness.Service.PageRequests);
        Assert.Equal(new GistPageRequest("42", 1, GistsPageHarness.PageSize, QueryFetchPolicy.NetworkOnly, GitHubRequestPriority.BackgroundRefresh), request);
    }

    [Fact]
    public async Task Initialize_WhenTheFirstPageFails_ShowsAnErrorAndDoesNotSynchronize()
    {
        await using GistsPageHarness harness = new();
        harness.Service.FailFirstPage = true;
        GistsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();

        Assert.True(viewModel.IsErrorVisible);
        Assert.Equal("Gists could not be loaded.", viewModel.ErrorMessage);
        Assert.False(viewModel.IsLoading);
        Assert.False(viewModel.IsLoadingMore);
        Assert.True(viewModel.IsEmpty);
        Assert.DoesNotContain(harness.Service.PageRequests, static request => request.FetchPolicy == QueryFetchPolicy.NetworkOnly);
        RecordedTelemetryEvent loaded = Assert.Single(harness.Events("gists.list.loaded"));
        Assert.Equal("Error", loaded.Properties["cache_state"]);
        Assert.Equal("error", loaded.Properties["result"]);
        Assert.Equal("cached_first", loaded.Properties["phase"]);
        Assert.Equal(TelemetryTaxonomy.CountBucket(0), loaded.Properties["count_bucket"]);
        Assert.False(string.IsNullOrWhiteSpace(loaded.Properties["duration_bucket"]));
    }

    [Fact]
    public async Task Initialize_WhenTheCacheFailsWithRowsShowing_KeepsTheRows()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = GistTestData.Cached(GistTestData.Library(2));
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();
        await viewModel.StopAsync();
        GistViewItem firstRow = viewModel.Gists[0];
        harness.Service.FailCachedLibrary = true;

        await viewModel.InitializeAsync();

        Assert.Equal("Showing saved gists. Sync is temporarily unavailable.", viewModel.ErrorMessage);
        Assert.Equal(2, viewModel.Gists.Count);
        Assert.Same(firstRow, viewModel.Gists[0]);
        Assert.False(viewModel.IsEmpty);
    }

    [Fact]
    public async Task Initialize_WithACancelledToken_EndsQuietly()
    {
        await using GistsPageHarness harness = new();
        harness.Service.CachedLibrary = GistTestData.Cached(GistTestData.Library(2));
        GistsPageViewModel viewModel = harness.Create();
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        await viewModel.InitializeAsync(cancellation.Token);

        Assert.False(viewModel.IsErrorVisible);
        Assert.False(viewModel.IsLoading);
        Assert.Empty(viewModel.Gists);
        Assert.True(viewModel.IsEmpty);
        Assert.Empty(harness.Service.PageRequests);
        Assert.Empty(harness.Events("gists.list.loaded"));
    }

    [Fact]
    public async Task Reinitialize_ForTheSameAccount_KeepsTheRows()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = GistTestData.Cached(GistTestData.Library(2));
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();
        GistViewItem selected = viewModel.SelectedGistItem!;
        await viewModel.StopAsync();
        List<string?> changes = [];
        viewModel.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        await viewModel.InitializeAsync();

        Assert.Same(selected, viewModel.SelectedGistItem);
        Assert.DoesNotContain(nameof(GistsPageViewModel.IsLoading), changes);
        Assert.Equal(2, harness.Service.CachedLibraryRequests.Count);
    }

    [Fact]
    public async Task AccountChange_AfterStopDestructivelyClearsPreviousAccountBeforeOfflineLoad()
    {
        await using GistsPageHarness harness = new();
        harness.Service.Offline = true;
        harness.Service.CachedLibraries["42"] = GistTestData.Cached([GistTestData.Gist("account-a", "Account A")]);
        harness.Service.CachedLibraries["84"] = new GistCachedLibrarySnapshot([], 0, false, CacheState.Miss);
        GistsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();
        Assert.Equal("42", viewModel.ActiveAccountPartition);
        Assert.Equal("account-a", Assert.Single(viewModel.Gists).StableKey);
        Assert.NotEmpty(viewModel.Files);
        await viewModel.StopAsync();

        harness.Auth.AuthenticatedUser = new GitHubUser { Id = 84, Login = "second-viewer" };
        await viewModel.InitializeAsync();

        Assert.Equal("84", viewModel.ActiveAccountPartition);
        Assert.Empty(viewModel.Gists);
        Assert.Empty(viewModel.Files);
        Assert.Null(viewModel.SelectedGistItem);
        Assert.Null(viewModel.SelectedFile);
    }

    [Fact]
    public async Task AccountChange_ToSignedOutDestructivelyClearsPreviousAccountState()
    {
        await using GistsPageHarness harness = new();
        harness.Service.Offline = true;
        harness.Service.CachedLibraries["42"] = GistTestData.Cached([GistTestData.Gist("account-a", "Account A")]);
        GistsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();
        Assert.NotEmpty(viewModel.Gists);
        Assert.NotEmpty(viewModel.Files);
        await viewModel.StopAsync();

        harness.Auth.AuthenticatedUser = null;
        harness.Auth.Token = static _ => null;
        await viewModel.InitializeAsync();

        Assert.Null(viewModel.ActiveAccountPartition);
        Assert.Empty(viewModel.Gists);
        Assert.Empty(viewModel.Files);
        Assert.Null(viewModel.SelectedGistItem);
        Assert.Null(viewModel.SelectedFile);
        Assert.True(viewModel.IsErrorVisible);
    }

    [Fact]
    public async Task AccountChange_ClearsThePreviousAccountsMessages()
    {
        await using GistsPageHarness harness = new();
        harness.Service.FailFirstPage = true;
        harness.Service.BlockSynchronization = true;
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();
        Assert.True(viewModel.IsErrorVisible);
        await viewModel.StopAsync();

        harness.Auth.AuthenticatedUser = new GitHubUser { Id = 84, Login = "second-viewer" };
        harness.Service.CachedLibraries["84"] = GistTestData.Cached(GistTestData.Library(1));
        await viewModel.InitializeAsync();

        Assert.False(viewModel.IsErrorVisible);
        Assert.Equal(string.Empty, viewModel.ErrorMessage);
        Assert.False(viewModel.IsDurabilityWarningVisible);
        Assert.False(viewModel.IsEmpty);
        Assert.Equal("gist-001", Assert.Single(viewModel.Gists).StableKey);
    }

    [Fact]
    public async Task AccountChange_ReplacesTheRowsInsteadOfMergingThem()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibraries["42"] = GistTestData.Cached([GistTestData.Gist("a", "Account A")]);
        harness.Service.CachedLibraries["84"] = GistTestData.Cached([GistTestData.Gist("b", "Account B")]);
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();
        await viewModel.StopAsync();

        harness.Auth.AuthenticatedUser = new GitHubUser { Id = 84, Login = "second-viewer" };
        await viewModel.InitializeAsync();
        viewModel.SetSort(GistLibrarySort.Title);
        await viewModel.WaitForProjectionAsync().WaitAsync(AsyncTestWait.HangGuard);

        Assert.Equal(["b"], viewModel.Gists.Select(static row => row.StableKey));
        Assert.Equal("b", viewModel.SelectedGistItem?.StableKey);
    }
}
