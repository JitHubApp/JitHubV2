using System;
using System.Collections.Generic;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.Telemetry;

namespace JitHub.Core.ViewModels.Gists;

/// <summary>The Gists page's telemetry events.</summary>
internal sealed class GistsPageTelemetry
{
    private readonly ITelemetryService _telemetry;

    public GistsPageTelemetry(ITelemetryService telemetry)
    {
        _telemetry = SafeTelemetryService.Wrap(telemetry);
    }

    public void TrackOpened() =>
        _telemetry.TrackEvent(
            "gists.opened",
            new Dictionary<string, string?> { ["source"] = TelemetryTaxonomy.Sources.Shell });

    /// <param name="filterType">"visibility", "sort" or "search".</param>
    public void TrackFilterChanged(string filterType) =>
        _telemetry.TrackEvent(
            "gists.filter.changed",
            new Dictionary<string, string?> { ["filter_type"] = filterType });

    /// <param name="phase">"cached_first" for the first rows, "reconciliation" for the full sync.</param>
    public void TrackListLoaded(
        CacheState state,
        string result,
        int count,
        string phase,
        TimeSpan duration) =>
        _telemetry.TrackEvent(
            "gists.list.loaded",
            new Dictionary<string, string?>
            {
                ["cache_state"] = state.ToString(),
                ["result"] = result,
                ["count_bucket"] = TelemetryTaxonomy.CountBucket(count),
                ["phase"] = phase,
                ["duration_bucket"] = TelemetrySanitizer.CreateDurationBucket(duration)
            });

    /// <param name="duration">How long the action took, or null when it isn't timed.</param>
    public void TrackAction(string action, string result, TimeSpan? duration = null)
    {
        try
        {
            _telemetry.TrackEvent(
                "gists.action.executed",
                new Dictionary<string, string?>
                {
                    ["action"] = action,
                    ["result"] = result,
                    ["duration_bucket"] = duration is null
                        ? null
                        : TelemetrySanitizer.CreateDurationBucket(duration.Value)
                });
        }
        catch (Exception ex)
        {
            HandledFailureReporter.Report(ex, "gists-telemetry");
        }
    }
}
