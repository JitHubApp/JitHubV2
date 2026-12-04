using System.ComponentModel;
using JitHub.Core.Services.Stars;
using JitHub.Core.ViewModels.Stars;

namespace JitHub.Core.Tests.TestSupport;

/// <summary>
/// Builds a Stars page view model on recording fakes, and loads it the way the page does.
/// </summary>
internal sealed class StarLibraryPageHarness : IDisposable
{
    private readonly List<StarLibraryPageViewModel> _viewModels = [];
    private int _firstEvent;

    public RecordingStarLibraryService Library { get; } = new();

    public ScriptedAuthService Auth { get; } = new();

    public FixedAccountService Accounts { get; } = new();

    public RecordingTelemetryService Telemetry { get; } = new();

    public RecordingStarLibraryNavigator Navigator { get; } = new();

    public StarLibrarySessionState Session { get; } = new();

    public RecordingTaskCoordinator Tasks { get; } = new();

    public ManualUiThreadDispatcher UiThread { get; } = new();

    public StarLibraryPageViewModel Create()
    {
        StarLibraryPageViewModel viewModel = new(
            Auth,
            Accounts,
            Library,
            Telemetry,
            Navigator,
            Session,
            Tasks,
            UiThread);
        _viewModels.Add(viewModel);
        return viewModel;
    }

    /// <summary>
    /// Creates a view model loaded from a cached page with <paramref name="ids"/>, drops the
    /// background load it schedules, then clears every record.
    /// </summary>
    public async Task<StarLibraryPageViewModel> CreateLoadedAsync(params long[] ids)
    {
        StarLibraryPage page = StarLibraryData.Page(StarLibraryData.Items(ids));
        Library.CachedPage = (_, _) => Task.FromResult(page);
        Library.Query = (_, _) => Task.FromResult(page);
        StarLibraryPageViewModel viewModel = Create();
        await viewModel.InitializeAsync();
        Tasks.DiscardPending();
        ClearRecords();
        return viewModel;
    }

    /// <summary>
    /// Creates a view model loaded from a cached page with <paramref name="ids"/>, runs the
    /// background load with <paramref name="snapshot"/>, then clears every record.
    /// </summary>
    public async Task<StarLibraryPageViewModel> CreateHydratedAsync(StarLibrarySnapshot snapshot, params long[] ids)
    {
        StarLibraryPage page = StarLibraryData.Page(StarLibraryData.Items(ids));
        Library.CachedPage = (_, _) => Task.FromResult(page);
        Library.Snapshot = (_, _) => Task.FromResult(snapshot);
        Library.Query = (_, _) => Task.FromResult(page);
        StarLibraryPageViewModel viewModel = Create();
        await viewModel.InitializeAsync();
        await Tasks.RunAllAsync();
        ClearRecords();
        return viewModel;
    }

    /// <summary>Gets the events with <paramref name="name"/>, as "key=value" lists without the duration bucket.</summary>
    public IReadOnlyList<string> Events(string name) =>
        Telemetry.Events
            .Skip(_firstEvent)
            .Where(item => string.Equals(item.Name, name, StringComparison.Ordinal))
            .Select(static item => string.Join(
                ' ',
                item.Properties
                    .Where(static property => property.Key != "duration_bucket")
                    .OrderBy(static property => property.Key, StringComparer.Ordinal)
                    .Select(static property => $"{property.Key}={property.Value ?? "null"}")))
            .ToArray();

    public void ClearRecords()
    {
        Library.ClearCalls();
        Auth.ClearTokenRequests();
        Tasks.ClearRecords();
        _firstEvent = Telemetry.Events.Count;
    }

    /// <summary>Records the names of the properties <paramref name="source"/> reports as changed.</summary>
    public static List<string> RecordChanges(INotifyPropertyChanged source)
    {
        List<string> changes = [];
        source.PropertyChanged += (_, args) =>
        {
            lock (changes)
            {
                changes.Add(args.PropertyName ?? string.Empty);
            }
        };
        return changes;
    }

    public void Dispose()
    {
        foreach (StarLibraryPageViewModel viewModel in _viewModels)
        {
            viewModel.Dispose();
        }
    }
}
