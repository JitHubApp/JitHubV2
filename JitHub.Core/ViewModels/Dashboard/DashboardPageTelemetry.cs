using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using JitHub.Core.Services.Dashboard;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.Telemetry;

namespace JitHub.Core.ViewModels.Dashboard;

/// <summary>The Home dashboard's telemetry events. Every event names "home" as its source.</summary>
internal sealed class DashboardPageTelemetry
{
    private const string Source = "home";
    private const string Feature = "dashboard";

    private readonly ITelemetryService _telemetry;

    public DashboardPageTelemetry(ITelemetryService telemetry)
    {
        _telemetry = SafeTelemetryService.Wrap(telemetry);
    }

    /// <summary>Starts <paramref name="operation"/> and reports it if it fails.</summary>
    public void RunInBackground(Func<Task> operation) =>
        BackgroundTaskObserver.Run(operation, Feature, _telemetry);

    public void TrackOpened() =>
        _telemetry.TrackEvent(
            "dashboard.opened",
            new Dictionary<string, string?> { ["source"] = Source });

    public void TrackRefreshStarted() =>
        _telemetry.TrackEvent(
            "dashboard.refresh.started",
            new Dictionary<string, string?>
            {
                ["source"] = Source,
                ["result"] = TelemetryTaxonomy.Results.Started
            });

    /// <summary>A refresh that ended without a snapshot.</summary>
    public void TrackRefreshCompleted(string result, TimeSpan duration) =>
        _telemetry.TrackEvent(
            "dashboard.refresh.completed",
            new Dictionary<string, string?>
            {
                ["source"] = Source,
                ["result"] = result,
                ["duration_bucket"] = TelemetrySanitizer.CreateDurationBucket(duration)
            });

    /// <summary>A refresh that showed <paramref name="snapshot"/>, with its overall cache state.</summary>
    public void TrackRefreshSucceeded(DashboardHomeSnapshot snapshot, TimeSpan duration) =>
        _telemetry.TrackEvent(
            "dashboard.refresh.completed",
            new Dictionary<string, string?>
            {
                ["source"] = Source,
                ["result"] = TelemetryTaxonomy.Results.Success,
                ["cache_state"] = OverallCacheState(snapshot).ToString(),
                ["duration_bucket"] = TelemetrySanitizer.CreateDurationBucket(duration)
            });

    public void TrackSection(string section, CacheState cacheState, string result) =>
        _telemetry.TrackEvent(
            "dashboard.section.loaded",
            new Dictionary<string, string?>
            {
                ["section"] = section,
                ["source"] = Source,
                ["cache_state"] = cacheState.ToString(),
                ["result"] = result
            });

    /// <summary>A repository card opened from <paramref name="section"/>.</summary>
    public void TrackRepositoryOpened(string section) =>
        _telemetry.TrackEvent(
            "dashboard.section.loaded",
            new Dictionary<string, string?>
            {
                ["section"] = section,
                ["source"] = Source,
                ["result"] = TelemetryTaxonomy.Results.Opened
            });

    public void TrackSideRailOpened() =>
        _telemetry.TrackEvent(
            "dashboard.side_rail.opened",
            new Dictionary<string, string?>
            {
                ["source"] = Source,
                ["result"] = TelemetryTaxonomy.Results.Opened
            });

    public void TrackCustomizeOpened() =>
        _telemetry.TrackEvent(
            "dashboard.customize.opened",
            new Dictionary<string, string?>
            {
                ["source"] = Source,
                ["result"] = TelemetryTaxonomy.Results.Opened
            });

    public void TrackCustomizeSaved() =>
        _telemetry.TrackEvent(
            "dashboard.customize.saved",
            new Dictionary<string, string?>
            {
                ["source"] = Source,
                ["result"] = TelemetryTaxonomy.Results.Success
            });

    /// <summary>The default layout was staged in the customize dialog; nothing is saved yet.</summary>
    public void TrackCustomizeReset() =>
        _telemetry.TrackEvent(
            "dashboard.customize.reset",
            new Dictionary<string, string?>
            {
                ["source"] = Source,
                ["result"] = "staged"
            });

    public void TrackWidgetToggled(string widget, bool isVisible) =>
        _telemetry.TrackEvent(
            "dashboard.widget.toggled",
            new Dictionary<string, string?>
            {
                ["widget"] = widget,
                ["source"] = Source,
                ["result"] = isVisible ? "shown" : "hidden"
            });

    public void TrackViewAll(string widget, string result) =>
        _telemetry.TrackEvent(
            "dashboard.widget.view_all.clicked",
            new Dictionary<string, string?>
            {
                ["source"] = Source,
                ["widget"] = widget,
                ["result"] = result
            });

    public void TrackQuickAction(string action, string result) =>
        _telemetry.TrackEvent(
            "dashboard.quick_action.executed",
            new Dictionary<string, string?>
            {
                ["action"] = action,
                ["source"] = Source,
                ["result"] = result
            });

    public void TrackReconnect(string result) =>
        _telemetry.TrackEvent(
            "dashboard.reconnect.clicked",
            new Dictionary<string, string?>
            {
                ["source"] = Source,
                ["result"] = result
            });

    /// <summary>Error if any section failed, then Stale, then Miss, otherwise Fresh.</summary>
    private static CacheState OverallCacheState(DashboardHomeSnapshot snapshot)
    {
        CacheState[] states =
        [
            snapshot.Metrics.CacheState,
            snapshot.RecentRepositories.CacheState,
            snapshot.RecentActivity.CacheState,
            snapshot.Notifications.CacheState,
            snapshot.RecommendedRepositories.CacheState
        ];

        if (states.Any(static state => state == CacheState.Error))
        {
            return CacheState.Error;
        }

        if (states.Any(static state => state is CacheState.Stale or CacheState.Refreshing))
        {
            return CacheState.Stale;
        }

        if (states.Any(static state => state == CacheState.Miss))
        {
            return CacheState.Miss;
        }

        return CacheState.Fresh;
    }
}
