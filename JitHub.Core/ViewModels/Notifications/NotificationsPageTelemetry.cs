using System;
using System.Collections.Generic;
using System.Net.Http;
using JitHub.Core.Models.GitHub.Notifications;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.GitHub.Transport;
using JitHub.Core.Services.Notifications;
using JitHub.Core.Services.Telemetry;

namespace JitHub.Core.ViewModels.Notifications;

/// <summary>The Notifications page's telemetry events.</summary>
internal sealed class NotificationsPageTelemetry
{
    private readonly ITelemetryService _telemetry;

    public NotificationsPageTelemetry(ITelemetryService telemetry)
    {
        _telemetry = SafeTelemetryService.Wrap(telemetry);
    }

    public void TrackOpened() =>
        _telemetry.TrackEvent(
            "notifications.opened",
            new Dictionary<string, string?> { ["source"] = TelemetryTaxonomy.Sources.Shell });

    public void TrackFilterChanged(NotificationListFilter filter) =>
        _telemetry.TrackEvent(
            "notifications.filter.changed",
            new Dictionary<string, string?> { ["filter_type"] = FilterValue(filter) });

    /// <summary>A page that arrived, fresh or from the cache after a failed refresh.</summary>
    public void TrackListLoaded(
        CachedResult<GitHubNotificationThread[]> result,
        int loadedCount,
        TimeSpan duration) =>
        _telemetry.TrackEvent(
            "notifications.list.loaded",
            new Dictionary<string, string?>
            {
                ["cache_state"] = result.CacheState.ToString(),
                ["result"] = result.RefreshError is null
                    ? TelemetryTaxonomy.Results.Success
                    : TelemetryTaxonomy.Results.CachedError,
                ["error_kind"] = result.RefreshError is null
                    ? null
                    : ErrorKind(result.RefreshError),
                ["count_bucket"] = TelemetryTaxonomy.CountBucket(loadedCount),
                ["duration_bucket"] = TelemetrySanitizer.CreateDurationBucket(duration)
            });

    public void TrackListLoadCancelled(TimeSpan duration) =>
        _telemetry.TrackEvent(
            "notifications.list.loaded",
            new Dictionary<string, string?>
            {
                ["result"] = TelemetryTaxonomy.Results.Cancelled,
                ["duration_bucket"] = TelemetrySanitizer.CreateDurationBucket(duration)
            });

    public void TrackListLoadFailed(Exception exception, TimeSpan duration) =>
        _telemetry.TrackEvent(
            "notifications.list.loaded",
            new Dictionary<string, string?>
            {
                ["result"] = TelemetryTaxonomy.Results.Error,
                ["error_kind"] = ErrorKind(exception),
                ["duration_bucket"] = TelemetrySanitizer.CreateDurationBucket(duration)
            });

    public void TrackAction(string action, string result) =>
        _telemetry.TrackEvent(
            "notifications.action.executed",
            new Dictionary<string, string?> { ["action"] = action, ["result"] = result });

    private static string FilterValue(NotificationListFilter filter) => filter switch
    {
        NotificationListFilter.Unread => TelemetryTaxonomy.FilterTypes.Unread,
        NotificationListFilter.Participating => TelemetryTaxonomy.FilterTypes.Participating,
        _ => TelemetryTaxonomy.FilterTypes.All
    };

    private static string ErrorKind(Exception exception) => exception switch
    {
        GitHubAuthenticationException => "authentication",
        GitHubApiException => "api",
        HttpRequestException => "network",
        OperationCanceledException => "cancelled",
        _ => "unexpected"
    };
}
