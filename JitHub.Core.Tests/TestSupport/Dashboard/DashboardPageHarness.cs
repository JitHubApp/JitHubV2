using JitHub.Core.Services.Dashboard;
using JitHub.Core.Services.Notifications;
using JitHub.Core.Tests.TestSupport.Notifications;
using JitHub.Core.ViewModels.Dashboard;

namespace JitHub.Core.Tests.TestSupport.Dashboard;

/// <summary>
/// Builds a Home dashboard view model on recording fakes, with the real layout service
/// and notification inbox.
/// </summary>
internal sealed class DashboardPageHarness
{
    private int _firstEvent;

    public DashboardPageHarness()
    {
        Layouts = new DashboardWidgetLayoutService(Settings);
    }

    public ScriptedAuthService Auth { get; } = new();

    public FixedAccountService Accounts { get; } = new();

    public ScriptedDashboardQueryService Dashboard { get; } = new();

    public MemorySettingService Settings { get; } = new();

    public DashboardWidgetLayoutService Layouts { get; }

    public RecordingTelemetryService Telemetry { get; } = new();

    public RecordingDashboardNavigator Navigator { get; } = new();

    public NotificationInboxState Inbox { get; } = new();

    public RecordingNotificationQueryService NotificationQueries { get; } = new();

    public DashboardPageViewModel Create() =>
        new(
            Auth,
            Accounts,
            Dashboard,
            Layouts,
            Telemetry,
            Navigator,
            Inbox,
            NotificationQueries);

    /// <summary>Creates a view model, loads <paramref name="snapshot"/>, then clears every record.</summary>
    public async Task<DashboardPageViewModel> CreateLoadedAsync(DashboardHomeSnapshot snapshot)
    {
        Dashboard.Returns(snapshot);
        DashboardPageViewModel viewModel = Create();
        await viewModel.InitializeAsync();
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

    /// <summary>Gets the names of every event since the last clear, oldest first.</summary>
    public IReadOnlyList<string> EventNames() =>
        Telemetry.Events.Skip(_firstEvent).Select(static item => item.Name).ToArray();

    public void ClearRecords()
    {
        Dashboard.ClearRequests();
        Auth.ClearTokenRequests();
        NotificationQueries.ClearRequests();
        Navigator.Calls.Clear();
        _firstEvent = Telemetry.Events.Count;
    }
}
