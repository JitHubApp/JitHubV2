using JitHub.Core.Models.GitHub.Gists;
using JitHub.Core.Services.Authentication;
using JitHub.Core.Services.Gists;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Tests.TestSupport;
using JitHub.Core.Tests.TestSupport.Gists;
using JitHub.Core.ViewModels.Gists;
using Xunit;

namespace JitHub.Core.Tests.ViewModels.Gists;

public sealed class GistsPageViewModelMutationTests
{
    private const string DegradedWarning =
        "GitHub completed the change, but JitHub could not save offline recovery data. Keep JitHub online until synchronization completes.";

    private const string ProjectionWarning =
        "GitHub completed the change, but JitHub could not refresh the local view. JitHub will reconcile in the background.";

    private const string BothWarning =
        "GitHub completed the change, but JitHub could not refresh the local view or save offline recovery data. JitHub will reconcile in the background.";

    [Fact]
    public async Task Create_SendsTheDraftAndSelectsTheNewGist()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = GistTestData.Cached([GistTestData.Gist("existing", "Existing")]);
        harness.Service.CachedDetailIsFresh = true;
        GistsPageViewModel viewModel = await harness.OpenWithSelectionAsync("existing");
        GistEditorSession session = viewModel.CreateNewEditorSession();
        session.Description = " New notes ";
        session.SelectedFile!.Content = "draft";

        bool succeeded = await viewModel.CreateGistAsync(session);

        Assert.True(succeeded);
        GitHubGistCreateRequest request = Assert.Single(harness.Service.CreateRequests);
        Assert.Equal("New notes", request.Description);
        Assert.Equal("draft", request.Files["file1.txt"].Content);
        Assert.Equal("created", viewModel.SelectedGistItem?.StableKey);
        Assert.Contains(viewModel.Gists, static row => row.StableKey == "created");
        Assert.False(viewModel.IsMutating);
        Assert.False(viewModel.IsErrorVisible);
        Assert.False(viewModel.IsDurabilityWarningVisible);
        Assert.Equal(["gist"], Assert.Single(harness.Auth.ScopeRequests));
        RecordedTelemetryEvent created = Assert.Single(harness.Actions("create"));
        Assert.Equal("success", created.Properties["result"]);
        Assert.False(string.IsNullOrWhiteSpace(created.Properties["duration_bucket"]));
    }

    [Fact]
    public async Task Create_WhenSignedOut_AsksToSignIn()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();
        harness.Auth.Token = static _ => null;

        bool succeeded = await viewModel.CreateGistAsync(viewModel.CreateNewEditorSession());

        Assert.False(succeeded);
        Assert.Equal("Sign in to create a gist.", viewModel.ErrorMessage);
        Assert.True(viewModel.IsErrorVisible);
        Assert.Equal(0, harness.Service.CreateCalls);
        Assert.Empty(harness.Auth.ScopeRequests);
        Assert.Equal("error", Assert.Single(harness.Actions("create")).Properties["result"]);
    }

    [Fact]
    public async Task Create_WithThePublicToken_SkipsTheScopeCheck()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Auth.Token = static _ => GitHubAuthenticationConstants.PublicAccessToken;
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();

        Assert.True(await viewModel.CreateGistAsync(viewModel.CreateNewEditorSession()));

        Assert.Empty(harness.Auth.ScopeRequests);
        Assert.Equal(1, harness.Service.CreateCalls);
    }

    [Fact]
    public async Task Create_WhenTheGistScopeIsRefused_KeepsTheDraft()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Auth.EnsureScopes = static _ => Task.FromResult(false);
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();

        bool succeeded = await viewModel.CreateGistAsync(viewModel.CreateNewEditorSession());

        Assert.False(succeeded);
        Assert.Equal("Reconnect GitHub to create or change gists. Your current draft is still available.", viewModel.ErrorMessage);
        Assert.Equal(0, harness.Service.CreateCalls);
        Assert.Equal("error", Assert.Single(harness.Actions("scope_upgrade")).Properties["result"]);
        Assert.Equal("error", Assert.Single(harness.Actions("create")).Properties["result"]);
    }

    [Fact]
    public async Task Create_WhenTheScopeCheckFails_KeepsTheDraft()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Auth.EnsureScopes = static _ => Task.FromException<bool>(new InvalidOperationException("Injected scope failure."));
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();

        bool succeeded = await viewModel.CreateGistAsync(viewModel.CreateNewEditorSession());

        Assert.False(succeeded);
        Assert.Equal("Reconnect GitHub to create or change gists. Your current draft is still available.", viewModel.ErrorMessage);
        Assert.Single(harness.Actions("scope_upgrade"));
    }

    [Fact]
    public async Task Create_WhenGitHubFails_KeepsTheDraftAndSynchronizes()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.FailMutation = true;
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();
        int pageRequestsBefore = harness.Service.PageRequests.Count;

        bool succeeded = await viewModel.CreateGistAsync(viewModel.CreateNewEditorSession());

        Assert.False(succeeded);
        Assert.Equal("The gist could not be created. Your draft is still available.", viewModel.ErrorMessage);
        Assert.False(viewModel.IsDurabilityWarningVisible);
        Assert.False(viewModel.IsMutating);
        Assert.Empty(viewModel.Gists);
        await AsyncTestWait.UntilAsync(() => harness.Service.PageRequests.Count > pageRequestsBefore, "synchronization to restart");
        Assert.Equal(QueryFetchPolicy.NetworkOnly, harness.Service.PageRequests[^1].FetchPolicy);
        Assert.Equal("error", Assert.Single(harness.Actions("create")).Properties["result"]);
    }

    [Theory]
    [InlineData("create")]
    [InlineData("edit")]
    [InlineData("delete")]
    public async Task Mutation_WhenTheTokenIsGoneAfterReconnecting_SaysAuthenticationIsUnavailable(string action)
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = GistTestData.Cached([GistTestData.Gist("one", "Notes")]);
        harness.Service.CachedDetailIsFresh = true;
        GistsPageViewModel viewModel = await harness.OpenWithSelectionAsync("one");
        harness.Auth.EnsureScopes = _ =>
        {
            harness.Auth.Token = static _ => null;
            return Task.FromResult(true);
        };

        bool succeeded = action switch
        {
            "create" => await viewModel.CreateGistAsync(viewModel.CreateNewEditorSession()),
            "edit" => await viewModel.UpdateSelectedGistAsync(viewModel.CreateEditEditorSession()!),
            _ => await viewModel.DeleteSelectedGistAsync()
        };

        Assert.False(succeeded);
        Assert.Equal("GitHub authentication is unavailable after reconnecting.", viewModel.ErrorMessage);
        Assert.Equal(0, harness.Service.CreateCalls + harness.Service.UpdateCalls + harness.Service.DeleteCalls);
        Assert.Equal("error", Assert.Single(harness.Actions(action)).Properties["result"]);
    }

    [Fact]
    public async Task Create_ShowsSavingOnlyWhileGitHubWorks()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = GistTestData.Cached([GistTestData.Gist("one", "Notes")]);
        harness.Service.CachedDetailIsFresh = true;
        GistsPageViewModel viewModel = await harness.OpenWithSelectionAsync("one");
        bool mutatingDuringCall = false;
        bool editableDuringCall = true;
        harness.Service.AfterRemoteSuccess = () =>
        {
            mutatingDuringCall = viewModel.IsMutating;
            editableDuringCall = viewModel.EditGistCommand.CanExecute(null) || viewModel.DeleteGistCommand.CanExecute(null);
        };

        Assert.True(await viewModel.CreateGistAsync(viewModel.CreateNewEditorSession()));

        Assert.True(mutatingDuringCall);
        Assert.False(editableDuringCall);
        Assert.False(viewModel.IsMutating);
        Assert.True(viewModel.EditGistCommand.CanExecute(null));
    }

    [Fact]
    public async Task Create_CancelsSynchronizationAndPendingDetailBeforeSaving()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = GistTestData.Cached([GistTestData.Gist("one", "Notes")]);
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();
        await harness.Service.SynchronizationStarted.Task.WaitAsync(AsyncTestWait.HangGuard);
        await harness.Service.DetailRefreshStarted.Task.WaitAsync(AsyncTestWait.HangGuard);
        bool cancelledBeforeSaving = false;
        harness.Service.AfterRemoteSuccess = () =>
            cancelledBeforeSaving = harness.Service.LastSynchronizationToken.IsCancellationRequested
                && harness.Service.LastDetailRefreshToken.IsCancellationRequested;

        Assert.True(await viewModel.CreateGistAsync(viewModel.CreateNewEditorSession()));

        Assert.True(cancelledBeforeSaving);
    }

    [Fact]
    public async Task Create_CancelsAPendingFullFileLoadBeforeSaving()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = GistTestData.Cached([GistTestData.Gist("one", "Large", truncated: true)]);
        harness.Service.CachedDetailIsFresh = true;
        GistsPageViewModel viewModel = await harness.OpenWithSelectionAsync("one");
        Task load = viewModel.LoadFullFileCommand.ExecuteAsync(null);
        await harness.Service.RawRefreshStarted.Task.WaitAsync(AsyncTestWait.HangGuard);
        bool cancelledBeforeSaving = false;
        harness.Service.AfterRemoteSuccess = () => cancelledBeforeSaving = harness.Service.LastRawRefreshToken.IsCancellationRequested;

        Assert.True(await viewModel.CreateGistAsync(viewModel.CreateNewEditorSession()));
        await AsyncTestWait.UntilAsync(() => load.IsCompleted, "the cancelled load to end");

        Assert.True(cancelledBeforeSaving);
    }

    [Fact]
    public async Task Create_RestartsSynchronizationAfterSaving()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();
        await harness.Service.SynchronizationStarted.Task.WaitAsync(AsyncTestWait.HangGuard);
        int networkPagesBefore = harness.Service.PageRequests.Count(static request => request.FetchPolicy == QueryFetchPolicy.NetworkOnly);

        Assert.True(await viewModel.CreateGistAsync(viewModel.CreateNewEditorSession()));

        Assert.Equal(networkPagesBefore + 1, harness.Service.PageRequests.Count(static request => request.FetchPolicy == QueryFetchPolicy.NetworkOnly));
    }

    [Fact]
    public async Task Create_CancelledByTheCallerBeforeGitHubAnswers_DoesNotSynchronize()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.BlockMutation = true;
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();
        using CancellationTokenSource cancellation = new();
        Task<bool> create = viewModel.CreateGistAsync(viewModel.CreateNewEditorSession(), cancellation.Token);
        await harness.Service.MutationStarted.Task.WaitAsync(AsyncTestWait.HangGuard);
        int pagesBefore = harness.Service.PageRequests.Count;

        cancellation.Cancel();

        Assert.False(await create.WaitAsync(AsyncTestWait.HangGuard));
        Assert.True(harness.Service.MutationCancellationObserved);
        Assert.Equal(pagesBefore, harness.Service.PageRequests.Count);
        Assert.False(viewModel.IsErrorVisible);
        Assert.False(viewModel.IsMutating);
        Assert.Equal("error", Assert.Single(harness.Actions("create")).Properties["result"]);
    }

    [Fact]
    public async Task Create_WithAnAlreadyCancelledToken_Throws()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => viewModel.CreateGistAsync(viewModel.CreateNewEditorSession(), cancellation.Token));

        Assert.Equal(0, harness.Service.CreateCalls);
        Assert.Empty(harness.Actions("create"));
    }

    [Fact]
    public async Task Create_ClearsAnEarlierError()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();
        viewModel.ReportActionError("Copy failed.", "copy_link");

        Assert.True(await viewModel.CreateGistAsync(viewModel.CreateNewEditorSession()));

        Assert.False(viewModel.IsErrorVisible);
        Assert.Equal(string.Empty, viewModel.ErrorMessage);
    }

    [Fact]
    public async Task StopAsync_CancelsAndDrainsOwnedMutation()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockMutation = true;
        harness.Service.SynchronizationItems = [];
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();
        GistEditorSession session = viewModel.CreateNewEditorSession();
        session.SelectedFile!.Content = "draft";

        Task<bool> mutation = viewModel.CreateGistAsync(session);
        await harness.Service.MutationStarted.Task.WaitAsync(AsyncTestWait.HangGuard);
        await viewModel.StopAsync().WaitAsync(AsyncTestWait.HangGuard);

        Assert.False(await mutation);
        Assert.True(harness.Service.MutationCancellationObserved);
        Assert.False(viewModel.IsMutating);
    }

    [Fact]
    public async Task RemoteMutationSuccess_WithDegradedDurability_ClosesSuccessfullyAndShowsSeparateWarning()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.MutationDurability = GistMutationDurability.Degraded;
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();
        GistEditorSession session = viewModel.CreateNewEditorSession();
        session.SelectedFile!.Content = "saved remotely";

        bool succeeded = await viewModel.CreateGistAsync(session);

        Assert.True(succeeded);
        Assert.False(viewModel.IsErrorVisible);
        Assert.True(viewModel.IsDurabilityWarningVisible);
        Assert.Equal(DegradedWarning, viewModel.DurabilityWarningMessage);
        Assert.Contains(viewModel.Gists, static gist => gist.StableKey == "created");
    }

    [Theory]
    [InlineData(GistMutationDurability.Durable, ProjectionWarning)]
    [InlineData(GistMutationDurability.Degraded, BothWarning)]
    public async Task RemoteCreateSuccess_WhenProjectionFails_RemainsCommittedAndRetrySafe(GistMutationDurability durability, string warning)
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.MutationDurability = durability;
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();
        InjectSingleProjectionFailure(viewModel);
        GistEditorSession session = viewModel.CreateNewEditorSession();
        session.SelectedFile!.Content = "saved remotely";

        bool succeeded = await viewModel.CreateGistAsync(session);

        Assert.True(succeeded);
        Assert.Equal(1, harness.Service.CreateCalls);
        Assert.False(viewModel.IsErrorVisible);
        Assert.True(viewModel.IsDurabilityWarningVisible);
        Assert.Equal(warning, viewModel.DurabilityWarningMessage);
        Assert.Equal("success", Assert.Single(harness.Actions("create")).Properties["result"]);
    }

    [Fact]
    public async Task DurableSuccess_ClearsAnEarlierWarning()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.MutationDurability = GistMutationDurability.Degraded;
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();
        Assert.True(await viewModel.CreateGistAsync(viewModel.CreateNewEditorSession()));
        harness.Service.MutationDurability = GistMutationDurability.Durable;

        Assert.True(await viewModel.CreateGistAsync(viewModel.CreateNewEditorSession()));

        Assert.False(viewModel.IsDurabilityWarningVisible);
        Assert.Equal(string.Empty, viewModel.DurabilityWarningMessage);
    }

    [Fact]
    public async Task RemoteCreateSuccess_WhenCallerCancelsAtResponseBoundary_RemainsCommitted()
    {
        await using GistsPageHarness harness = new();
        using CancellationTokenSource cancellation = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.AfterRemoteSuccess = cancellation.Cancel;
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();
        GistEditorSession session = viewModel.CreateNewEditorSession();
        session.SelectedFile!.Content = "saved remotely";

        bool succeeded = await viewModel.CreateGistAsync(session, cancellation.Token);

        Assert.True(succeeded);
        Assert.True(cancellation.IsCancellationRequested);
        Assert.Equal(1, harness.Service.CreateCalls);
        Assert.False(viewModel.IsErrorVisible);
        Assert.Contains(viewModel.Gists, static gist => gist.StableKey == "created");
    }

    [Fact]
    public async Task RemoteCreateSuccess_WhenCallerCancelsAtResponseBoundary_StillSynchronizes()
    {
        await using GistsPageHarness harness = new();
        using CancellationTokenSource cancellation = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.AfterRemoteSuccess = cancellation.Cancel;
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();
        await harness.Service.SynchronizationStarted.Task.WaitAsync(AsyncTestWait.HangGuard);
        int networkPagesBefore = harness.Service.PageRequests.Count(static request => request.FetchPolicy == QueryFetchPolicy.NetworkOnly);

        Assert.True(await viewModel.CreateGistAsync(viewModel.CreateNewEditorSession(), cancellation.Token));

        Assert.Equal(networkPagesBefore + 1, harness.Service.PageRequests.Count(static request => request.FetchPolicy == QueryFetchPolicy.NetworkOnly));
    }

    [Fact]
    public async Task RemoteCreateSuccess_WhenTelemetryThrows_RemainsCommittedAndRetrySafe()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        GistsPageViewModel viewModel = harness.Create(new ThrowingActionTelemetryService());
        await viewModel.InitializeAsync();
        GistEditorSession session = viewModel.CreateNewEditorSession();
        session.SelectedFile!.Content = "saved remotely";

        bool succeeded = await viewModel.CreateGistAsync(session);

        Assert.True(succeeded);
        Assert.Equal(1, harness.Service.CreateCalls);
        Assert.False(viewModel.IsErrorVisible);
        Assert.Contains(viewModel.Gists, static gist => gist.StableKey == "created");
    }

    [Fact]
    public async Task RemoteCreateSuccess_WhenBackgroundReconciliationFails_RemainsCommittedWithWarning()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();
        harness.Service.FailSynchronization = true;
        GistEditorSession session = viewModel.CreateNewEditorSession();
        session.SelectedFile!.Content = "saved remotely";

        bool succeeded = await viewModel.CreateGistAsync(session);
        await harness.Service.SynchronizationFailed.Task.WaitAsync(AsyncTestWait.HangGuard);
        await AsyncTestWait.UntilAsync(() => viewModel.IsDurabilityWarningVisible);

        Assert.True(succeeded);
        Assert.Equal(1, harness.Service.CreateCalls);
        Assert.False(viewModel.IsErrorVisible);
        Assert.Equal(ProjectionWarning, viewModel.DurabilityWarningMessage);
    }

    [Fact]
    public async Task Update_SendsTheChangesAndShowsTheSavedGist()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = GistTestData.Cached([GistTestData.Gist("one", "Before")]);
        harness.Service.CachedDetailIsFresh = true;
        harness.Service.UpdatedGist = static (id, request) => GistTestData.GistWithFiles(id, request.Description, GistTestData.File("renamed.txt", "content"));
        GistsPageViewModel viewModel = await harness.OpenWithSelectionAsync("one");
        GistViewItem row = viewModel.SelectedGistItem!;
        GistEditorSession session = viewModel.CreateEditEditorSession()!;
        session.Description = "After";
        session.SelectedFile!.Filename = "renamed.txt";

        bool succeeded = await viewModel.UpdateSelectedGistAsync(session);

        Assert.True(succeeded);
        (string gistId, GitHubGistUpdateRequest request) = Assert.Single(harness.Service.UpdateRequests);
        Assert.Equal("one", gistId);
        Assert.Equal("After", request.Description);
        Assert.Equal("renamed.txt", request.Files["sample.txt"]!.Filename);
        Assert.Same(row, viewModel.SelectedGistItem);
        Assert.Equal("After", row.Title);
        Assert.Equal("After", viewModel.SelectedDescription);
        Assert.Equal(["renamed.txt"], viewModel.Files.Select(static file => file.StableKey));
        Assert.Equal("renamed.txt", viewModel.SelectedFile?.StableKey);
        Assert.Equal("success", Assert.Single(harness.Actions("edit")).Properties["result"]);
    }

    [Fact]
    public async Task Update_WithoutASelection_DoesNothing()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();

        bool succeeded = await viewModel.UpdateSelectedGistAsync(GistEditorSession.CreateNew());

        Assert.False(succeeded);
        Assert.Equal(0, harness.Service.UpdateCalls);
        Assert.False(viewModel.IsErrorVisible);
        Assert.Empty(harness.Auth.ScopeRequests);
        Assert.Equal("error", Assert.Single(harness.Actions("edit")).Properties["result"]);
    }

    [Fact]
    public async Task Update_WhenGitHubFails_KeepsTheEdits()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = GistTestData.Cached([GistTestData.Gist("one", "Before")]);
        harness.Service.CachedDetailIsFresh = true;
        harness.Service.FailMutation = true;
        GistsPageViewModel viewModel = await harness.OpenWithSelectionAsync("one");
        GistEditorSession session = viewModel.CreateEditEditorSession()!;
        session.Description = "After";

        bool succeeded = await viewModel.UpdateSelectedGistAsync(session);

        Assert.False(succeeded);
        Assert.Equal("The gist could not be saved. Your edits are still available.", viewModel.ErrorMessage);
        Assert.Equal("Before", viewModel.SelectedDescription);
        Assert.Equal("error", Assert.Single(harness.Actions("edit")).Properties["result"]);
    }

    [Fact]
    public async Task RemoteUpdateSuccess_WhenProjectionFails_RemainsCommittedAndRetrySafe()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = new GistCachedLibrarySnapshot([GistTestData.Gist("one", "Before")], 1, true, CacheState.Fresh);
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();
        await AsyncTestWait.UntilAsync(() => viewModel.SelectedGistItem?.StableKey == "one");
        GistEditorSession session = viewModel.CreateEditEditorSession()!;
        session.Description = "After";
        InjectSingleProjectionFailure(viewModel);

        bool succeeded = await viewModel.UpdateSelectedGistAsync(session);

        Assert.True(succeeded);
        Assert.Equal(1, harness.Service.UpdateCalls);
        Assert.False(viewModel.IsErrorVisible);
        Assert.True(viewModel.IsDurabilityWarningVisible);
        Assert.Equal("Updated remotely", viewModel.SelectedGistItem?.Gist.Description);
    }

    [Fact]
    public async Task Delete_RemovesTheGistAndSelectsTheNextOne()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = GistTestData.Cached(GistTestData.Library(2));
        harness.Service.CachedDetailIsFresh = true;
        GistsPageViewModel viewModel = await harness.OpenWithSelectionAsync("gist-001");

        bool succeeded = await viewModel.DeleteSelectedGistAsync();

        Assert.True(succeeded);
        Assert.Equal(["gist-001"], harness.Service.DeleteRequests);
        Assert.Equal(["gist-002"], viewModel.Gists.Select(static row => row.StableKey));
        Assert.Equal("gist-002", viewModel.SelectedGistItem?.StableKey);
        Assert.Equal("success", Assert.Single(harness.Actions("delete")).Properties["result"]);
    }

    [Fact]
    public async Task Delete_WithoutASelection_DoesNothing()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();

        Assert.False(await viewModel.DeleteSelectedGistAsync());

        Assert.Equal(0, harness.Service.DeleteCalls);
        Assert.False(viewModel.IsErrorVisible);
        Assert.Equal("error", Assert.Single(harness.Actions("delete")).Properties["result"]);
    }

    [Fact]
    public async Task Delete_WhenGitHubFails_KeepsTheGist()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = GistTestData.Cached([GistTestData.Gist("one", "Keep me")]);
        harness.Service.CachedDetailIsFresh = true;
        harness.Service.FailMutation = true;
        GistsPageViewModel viewModel = await harness.OpenWithSelectionAsync("one");

        Assert.False(await viewModel.DeleteSelectedGistAsync());

        Assert.Equal("The gist could not be deleted. Nothing was removed locally.", viewModel.ErrorMessage);
        Assert.Equal("one", Assert.Single(viewModel.Gists).StableKey);
        Assert.Equal("one", viewModel.SelectedGistItem?.StableKey);
    }

    [Fact]
    public async Task RemoteDeleteSuccess_WhenProjectionFails_ClearsStaleErrorAndRemainsCommitted()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = new GistCachedLibrarySnapshot([GistTestData.Gist("one", "Delete me")], 1, true, CacheState.Fresh);
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();
        await AsyncTestWait.UntilAsync(() => viewModel.SelectedGistItem?.StableKey == "one");
        viewModel.ReportActionError("A previous delete failed.", "delete");
        InjectSingleProjectionFailure(viewModel);

        bool succeeded = await viewModel.DeleteSelectedGistAsync();

        Assert.True(succeeded);
        Assert.Equal(1, harness.Service.DeleteCalls);
        Assert.False(viewModel.IsErrorVisible);
        Assert.Equal(string.Empty, viewModel.ErrorMessage);
        Assert.True(viewModel.IsDurabilityWarningVisible);
        Assert.Null(viewModel.SelectedGistItem);
    }

    [Theory]
    [InlineData(GistMutationDurability.Durable, false)]
    [InlineData(GistMutationDurability.Degraded, true)]
    public async Task RemoteDeleteSuccess_ClearsStaleErrorBeforeSuccessWarning(
        GistMutationDurability durability,
        bool expectsWarning)
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = new GistCachedLibrarySnapshot([GistTestData.Gist("one", "Delete me")], 1, true, CacheState.Fresh);
        harness.Service.MutationDurability = durability;
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();
        await AsyncTestWait.UntilAsync(() => viewModel.SelectedGistItem?.StableKey == "one");
        viewModel.ReportActionError("A previous delete failed.", "delete");

        bool succeeded = await viewModel.DeleteSelectedGistAsync();

        Assert.True(succeeded);
        Assert.Equal(1, harness.Service.DeleteCalls);
        Assert.False(viewModel.IsErrorVisible);
        Assert.Equal(string.Empty, viewModel.ErrorMessage);
        Assert.Equal(expectsWarning, viewModel.IsDurabilityWarningVisible);
        if (expectsWarning)
        {
            Assert.Equal(DegradedWarning, viewModel.DurabilityWarningMessage);
        }

        Assert.Null(viewModel.SelectedGistItem);
    }

    private static void InjectSingleProjectionFailure(GistsPageViewModel viewModel)
    {
        EventHandler? handler = null;
        handler = (_, _) =>
        {
            viewModel.VisibleProjectionApplying -= handler;
            throw new InvalidOperationException("Injected post-commit projection failure.");
        };
        viewModel.VisibleProjectionApplying += handler;
    }
}
