using JitHub.Core.Models.GitHub.Notifications;
using JitHub.Core.Services.Lifecycle;
using JitHub.Core.Services.Notifications;
using JitHub.Core.Services.Telemetry;
using JitHub.Core.ViewModels.Notifications;
using Microsoft.Extensions.Time.Testing;

namespace JitHub.Core.Tests.TestSupport.Notifications;

/// <summary>
/// Builds a Notifications page view model on recording fakes, a real task coordinator and a
/// manual clock, so tests decide when polls, delays and prefetch waits happen.
/// </summary>
internal sealed class NotificationsPageHarness : IDisposable
{
    /// <summary>How often the page asks GitHub for its first page again.</summary>
    public static readonly TimeSpan PollInterval = TimeSpan.FromMinutes(1);

    /// <summary>How long the page waits after opening an unread thread before marking it read.</summary>
    public static readonly TimeSpan MarkReadAfterOpenDelay = TimeSpan.FromMilliseconds(250);

    /// <summary>How long the pointer must rest on a row before the page prefetches its destination.</summary>
    public static readonly TimeSpan PrefetchDwell = TimeSpan.FromMilliseconds(150);

    private readonly object _gate = new();
    private readonly List<NotificationsPageViewModel> _viewModels = [];
    private readonly List<string> _opened = [];
    private int _firstEvent;

    public RecordingNotificationQueryService Service { get; } = new();

    public ScriptedAuthService Auth { get; } = new();

    public FixedAccountService Accounts { get; } = new();

    public RecordingTelemetryService Telemetry { get; } = new();

    public NotificationInboxState Inbox { get; } = new();

    public FakeTimeProvider Time { get; } = new();

    public ApplicationTaskCoordinator Tasks { get; } = new();

    /// <summary>Gets or sets the destination prefetch the next view model gets. Null means none.</summary>
    public Func<GitHubNotificationThread, CancellationToken, Task>? Prefetch { get; set; }

    /// <summary>Gets each thread the page opened, as "id source", oldest first.</summary>
    public IReadOnlyList<string> Opened
    {
        get
        {
            lock (_gate)
            {
                return _opened.ToArray();
            }
        }
    }

    public NotificationsPageViewModel Create(ITelemetryService? telemetry = null)
    {
        NotificationsPageViewModel viewModel = new(
            Service,
            Auth,
            Accounts,
            telemetry ?? Telemetry,
            Inbox,
            (thread, source) =>
            {
                lock (_gate)
                {
                    _opened.Add($"{thread.Id} {source}");
                }
            },
            Tasks,
            Prefetch,
            Time);
        _viewModels.Add(viewModel);
        return viewModel;
    }

    /// <summary>
    /// Creates a view model whose pages hold unread threads with <paramref name="ids"/>, loads it,
    /// and clears every record. Each request gets new thread objects, as a real response would.
    /// </summary>
    public async Task<NotificationsPageViewModel> CreateLoadedAsync(params string[] ids)
    {
        Service.Page = (_, _) => Task.FromResult(NotificationTestData.Result(
            ids.Select(static id => NotificationTestData.Thread(id)).ToArray()));
        NotificationsPageViewModel viewModel = Create();
        await viewModel.InitializeAsync();
        ClearRecords();
        return viewModel;
    }

    /// <summary>
    /// Moves the clock to the next poll and waits until that poll asks for its first page.
    /// </summary>
    /// <remarks>
    /// A poll that is still running when the clock moves starts the next one as soon as it
    /// finishes, so the next poll's request also proves the previous poll is done. Call this
    /// only when no other page request can start in the meantime.
    /// </remarks>
    public async Task<NotificationPageRequest> StartPollAsync()
    {
        int requests = Service.PageRequests.Count;
        Time.Advance(PollInterval);
        await AsyncTestWait.UntilAsync(() => Service.PageRequests.Count > requests, "the next poll's page request");
        return Service.PageRequests[requests];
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

    /// <summary>Gets the duration bucket of each event with <paramref name="name"/>.</summary>
    public IReadOnlyList<string?> DurationBuckets(string name) =>
        Telemetry.Events
            .Skip(_firstEvent)
            .Where(item => string.Equals(item.Name, name, StringComparison.Ordinal))
            .Select(static item => item.Properties.TryGetValue("duration_bucket", out string? bucket) ? bucket : null)
            .ToArray();

    public void ClearRecords()
    {
        Service.ClearRequests();
        Auth.ClearTokenRequests();
        lock (_gate)
        {
            _opened.Clear();
        }

        _firstEvent = Telemetry.Events.Count;
    }

    public void Dispose()
    {
        foreach (NotificationsPageViewModel viewModel in _viewModels)
        {
            viewModel.Dispose();
        }

        Tasks.Dispose();
    }
}
