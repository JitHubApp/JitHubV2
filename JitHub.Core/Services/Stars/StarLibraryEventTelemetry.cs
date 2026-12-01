using System;
using System.Collections.Generic;
using JitHub.Core.Services.Telemetry;

namespace JitHub.Core.Services.Stars;

/// <summary>
/// Reports star library events without names, IDs or other details about the stars.
/// </summary>
internal sealed class StarLibraryEventTelemetry
{
    private readonly ITelemetryService _telemetry;

    public StarLibraryEventTelemetry(ITelemetryService telemetry)
    {
        _telemetry = SafeTelemetryService.Wrap(telemetry);
    }

    public void TrackSynchronization(string result, bool fullSync, TimeSpan duration, int count) =>
        TrackEventSafely("stars.sync.completed", new Dictionary<string, string?>
        {
            ["result"] = result,
            ["source"] = fullSync ? TelemetryTaxonomy.Sources.Full : TelemetryTaxonomy.Sources.Incremental,
            ["duration_bucket"] = TelemetrySanitizer.CreateDurationBucket(duration),
            ["count_bucket"] = TelemetryTaxonomy.CountBucket(count)
        });

    public void TrackAction(string action, string result) =>
        TrackEventSafely("stars.action.executed", new Dictionary<string, string?>
        {
            ["action"] = action,
            ["result"] = result
        });

    public void TrackHydration(string result, string cacheState) =>
        TrackEventSafely("stars.action.executed", new Dictionary<string, string?>
        {
            ["action"] = TelemetryTaxonomy.Actions.Hydrate,
            ["result"] = result,
            ["cache_state"] = cacheState
        });

    public void TrackCategory(string eventName, string action) =>
        TrackEventSafely(eventName, new Dictionary<string, string?>
        {
            ["action"] = action,
            ["result"] = TelemetryTaxonomy.Results.Success
        });

    public void TrackMembership(string action, int count) =>
        TrackEventSafely("stars.membership.changed", new Dictionary<string, string?>
        {
            ["action"] = action,
            ["result"] = TelemetryTaxonomy.Results.Success,
            ["count_bucket"] = TelemetryTaxonomy.CountBucket(count)
        });

    private void TrackEventSafely(string eventName, IReadOnlyDictionary<string, string?> properties)
    {
        try
        {
            _telemetry.TrackEvent(eventName, properties);
        }
        catch
        {
            // Store state is authoritative; telemetry must never change an operation's result.
        }
    }
}
