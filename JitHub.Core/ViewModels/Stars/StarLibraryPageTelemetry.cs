using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using JitHub.Core.Services.Stars;
using JitHub.Core.Services.Telemetry;

namespace JitHub.Core.ViewModels.Stars;

/// <summary>The Stars page's telemetry events.</summary>
internal sealed class StarLibraryPageTelemetry
{
    private const string LocalCache = "local";
    private const string CacheMiss = "miss";

    private readonly ITelemetryService _telemetry;

    public StarLibraryPageTelemetry(ITelemetryService telemetry)
    {
        _telemetry = SafeTelemetryService.Wrap(telemetry);
    }

    public void TrackOpened(string result, bool showedLocalRows, TimeSpan duration) =>
        StarLibraryTelemetry.TrackOpened(_telemetry, result, showedLocalRows ? LocalCache : CacheMiss, duration);

    public void TrackAuthenticationUnavailable(TimeSpan duration) =>
        StarLibraryTelemetry.TrackAuthenticationUnavailable(_telemetry, duration);

    public void TrackAction(string action, string result) =>
        _telemetry.TrackEvent("stars.action.executed", new Dictionary<string, string?> { ["action"] = action, ["result"] = result });

    /// <summary>
    /// Runs a refresh for a sort, filter, search or navigation change and records
    /// how it ended: applied, deferred behind another refresh, cancelled or failed.
    /// </summary>
    public async Task TrackQueryChangeAsync(string filterType, StarLibrarySort sort, Func<Task<bool>> refresh)
    {
        bool isSort = string.Equals(filterType, "sort", StringComparison.Ordinal);
        Stopwatch duration = Stopwatch.StartNew();
        Dictionary<string, string?> properties = new()
        {
            ["filter_type"] = isSort ? null : filterType,
            ["sort"] = isSort ? TelemetryTaxonomy.EnumValue(sort) : null
        };

        try
        {
            bool applied = await refresh();
            properties["result"] = applied ? TelemetryTaxonomy.Results.Success : "deferred";
        }
        catch (OperationCanceledException)
        {
            properties["result"] = TelemetryTaxonomy.Results.Cancelled;
            throw;
        }
        catch
        {
            properties["result"] = TelemetryTaxonomy.Results.Error;
            throw;
        }
        finally
        {
            properties["duration_bucket"] = TelemetrySanitizer.CreateDurationBucket(duration.Elapsed);
            if (isSort)
            {
                _telemetry.TrackEvent("stars.sort.changed", properties);
            }
            else
            {
                _telemetry.TrackEvent("stars.filter.changed", properties);
            }
        }
    }
}
