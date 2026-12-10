using JitHub.Core.Services.Telemetry;
using JitHub.Core.ViewModels.Gists;

namespace JitHub.Core.Tests.TestSupport.Gists;

/// <summary>
/// Builds a Gists page view model on a scripted Gist service, a scripted sign-in and a
/// recording telemetry sink. Disposing it stops every view model it built.
/// </summary>
internal sealed class GistsPageHarness : IAsyncDisposable
{
    /// <summary>How many gists the page asks for in each page.</summary>
    public const int PageSize = 100;

    private readonly List<GistsPageViewModel> _viewModels = [];

    public ScriptedGistQueryService Service { get; } = new();

    public ScriptedAuthService Auth { get; } = new();

    public FixedAccountService Accounts { get; } = new();

    public RecordingTelemetryService Telemetry { get; } = new();

    public GistsPageViewModel Create(ITelemetryService? telemetry = null)
    {
        GistsPageViewModel viewModel = new(Service, Auth, Accounts, telemetry ?? Telemetry);
        _viewModels.Add(viewModel);
        return viewModel;
    }

    /// <summary>Creates a view model, opens it and waits until its first row is selected.</summary>
    public async Task<GistsPageViewModel> OpenWithSelectionAsync(string gistId)
    {
        GistsPageViewModel viewModel = Create();
        await viewModel.InitializeAsync();
        await AsyncTestWait.UntilAsync(
            () => viewModel.SelectedGistItem?.StableKey == gistId,
            $"gist {gistId} to be selected");
        return viewModel;
    }

    /// <summary>Gets the telemetry events with the given name, oldest first.</summary>
    public RecordedTelemetryEvent[] Events(string name) =>
        Telemetry.Events.Where(entry => string.Equals(entry.Name, name, StringComparison.Ordinal)).ToArray();

    /// <summary>Gets the "gists.action.executed" events for one action, oldest first.</summary>
    public RecordedTelemetryEvent[] Actions(string action) =>
        Events("gists.action.executed")
            .Where(entry => entry.Properties.TryGetValue("action", out string? value) && value == action)
            .ToArray();

    public async ValueTask DisposeAsync()
    {
        foreach (GistsPageViewModel viewModel in _viewModels)
        {
            await viewModel.StopAsync().WaitAsync(AsyncTestWait.HangGuard);
        }
    }
}
