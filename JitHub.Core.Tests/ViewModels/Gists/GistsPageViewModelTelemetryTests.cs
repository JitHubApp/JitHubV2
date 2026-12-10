using JitHub.Core.Models.GitHub.Gists;
using JitHub.Core.Services.Gists;
using JitHub.Core.Tests.TestSupport;
using JitHub.Core.Tests.TestSupport.Gists;
using JitHub.Core.ViewModels.Gists;
using Xunit;

namespace JitHub.Core.Tests.ViewModels.Gists;

public sealed class GistsPageViewModelTelemetryTests
{
    [Fact]
    public async Task Telemetry_RecordsSanitizedDurationsForCachedContentReconciliationDetailAndMutation()
    {
        await using GistsPageHarness harness = new();
        GitHubGist gist = GistTestData.Gist("one", "Cached");
        harness.Service.CachedLibrary = GistTestData.Cached([gist]);
        harness.Service.SynchronizationItems = [gist];
        harness.Service.CachedDetail = gist;
        harness.Service.FreshDetail = gist;
        harness.Service.ReleaseDetailRefresh.TrySetResult();
        GistsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();
        await AsyncTestWait.UntilAsync(() => HasTimedEvent(harness, "gists.list.loaded", "phase", "reconciliation"));
        await AsyncTestWait.UntilAsync(() => HasTimedEvent(harness, "gists.action.executed", "action", "detail_selection"));
        GistEditorSession session = viewModel.CreateNewEditorSession();
        session.SelectedFile!.Content = "timed mutation";
        Assert.True(await viewModel.CreateGistAsync(session));

        Assert.True(HasTimedEvent(harness, "gists.list.loaded", "phase", "cached_first"));
        Assert.True(HasTimedEvent(harness, "gists.list.loaded", "phase", "reconciliation"));
        Assert.True(HasTimedEvent(harness, "gists.action.executed", "action", "detail_selection"));
        Assert.True(HasTimedEvent(harness, "gists.action.executed", "action", "create"));
        Assert.All(
            harness.Telemetry.Events.Where(static entry => entry.Properties.TryGetValue("duration_bucket", out string? value) && value is not null),
            static entry => Assert.Matches("^(lt_|gte_)", entry.Properties["duration_bucket"]!));
    }

    [Fact]
    public async Task ThrowingTelemetry_DoesNotTurnSuccessfulInitializationIntoLoadFailure()
    {
        await using GistsPageHarness harness = new();
        GitHubGist gist = GistTestData.Gist("safe-boundary", "Cached");
        harness.Service.CachedLibrary = GistTestData.Cached([gist]);
        harness.Service.SynchronizationItems = [gist];
        harness.Service.CachedDetail = gist;
        harness.Service.FreshDetail = gist;
        harness.Service.ReleaseDetailRefresh.TrySetResult();
        GistsPageViewModel viewModel = harness.Create(new ThrowingTelemetryService());

        await viewModel.InitializeAsync();

        Assert.Single(viewModel.Gists);
        Assert.False(viewModel.IsErrorVisible);
    }

    [Theory]
    [InlineData("share")]
    [InlineData("copy_link")]
    [InlineData("copy_file")]
    [InlineData("save_file")]
    public async Task SuccessHelpers_ReportTheirAction(string action)
    {
        await using GistsPageHarness harness = new();
        GistsPageViewModel viewModel = harness.Create();

        switch (action)
        {
            case "share":
                viewModel.TrackShareSuccess();
                break;
            case "copy_link":
                viewModel.TrackCopySuccess();
                break;
            case "copy_file":
                viewModel.TrackCopyFileSuccess();
                break;
            default:
                viewModel.TrackActionSuccess(action);
                break;
        }

        RecordedTelemetryEvent entry = Assert.Single(harness.Telemetry.Events);
        Assert.Equal("gists.action.executed", entry.Name);
        Assert.Equal(action, entry.Properties["action"]);
        Assert.Equal("success", entry.Properties["result"]);
        Assert.Null(entry.Properties["duration_bucket"]);
        Assert.Equal(3, entry.Properties.Count);
    }

    [Fact]
    public async Task ReportActionError_ShowsTheMessageAndReportsTheAction()
    {
        await using GistsPageHarness harness = new();
        GistsPageViewModel viewModel = harness.Create();

        viewModel.ReportActionError("The link could not be copied.", "copy_link");

        Assert.True(viewModel.IsErrorVisible);
        Assert.Equal("The link could not be copied.", viewModel.ErrorMessage);
        RecordedTelemetryEvent entry = Assert.Single(harness.Telemetry.Events);
        Assert.Equal("gists.action.executed", entry.Name);
        Assert.Equal("copy_link", entry.Properties["action"]);
        Assert.Equal("error", entry.Properties["result"]);
    }

    [Fact]
    public async Task ListLoaded_ReportsOnlyItsSanitizedProperties()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        harness.Service.CachedLibrary = GistTestData.Cached(GistTestData.Library(2));
        GistsPageViewModel viewModel = harness.Create();

        await viewModel.InitializeAsync();

        RecordedTelemetryEvent loaded = Assert.Single(harness.Events("gists.list.loaded"));
        Assert.Equal(
            ["cache_state", "count_bucket", "duration_bucket", "phase", "result"],
            loaded.Properties.Keys.OrderBy(static key => key, StringComparer.Ordinal));
    }

    [Fact]
    public async Task FilterChanged_ReportsOnlyTheFilterType()
    {
        await using GistsPageHarness harness = new();
        harness.Service.BlockSynchronization = true;
        GistsPageViewModel viewModel = harness.Create();
        await viewModel.InitializeAsync();

        viewModel.SetSort(GistLibrarySort.Title);

        RecordedTelemetryEvent changed = Assert.Single(harness.Events("gists.filter.changed"));
        Assert.Equal("sort", Assert.Single(changed.Properties).Value);
    }

    private static bool HasTimedEvent(GistsPageHarness harness, string name, string property, string value) =>
        harness.Telemetry.Events.Any(entry =>
            string.Equals(entry.Name, name, StringComparison.Ordinal) &&
            entry.Properties.TryGetValue(property, out string? actual) &&
            string.Equals(actual, value, StringComparison.Ordinal) &&
            entry.Properties.TryGetValue("duration_bucket", out string? duration) &&
            !string.IsNullOrWhiteSpace(duration));
}
