using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using JitHub.Core.Services.GitHub.Transport;

namespace JitHub.Core.Services.GitHub.Client;

/// <summary>
/// Works out from a failed reply's status, message and headers whether it is
/// a rate limit, and how long to wait.
/// </summary>
internal static class GitHubRateLimitHeaders
{
    public static bool TryGetRateLimitRetryDelay(
        HttpResponseMessage response,
        string message,
        out TimeSpan retryDelay)
    {
        retryDelay = TimeSpan.Zero;
        bool hasRetryAfter = response.Headers.RetryAfter is not null;
        bool hasExhaustedPrimaryLimit =
            TryGetInt64Header(response, "X-RateLimit-Remaining", out long remaining) && remaining == 0;
        bool isRateLimitStatus =
            response.StatusCode == HttpStatusCode.TooManyRequests ||
            (response.StatusCode == HttpStatusCode.Forbidden &&
                (hasExhaustedPrimaryLimit || IsRateLimitMessage(message)));
        if (!hasRetryAfter && !isRateLimitStatus)
        {
            return false;
        }

        if (response.Headers.RetryAfter?.Delta is TimeSpan delta)
        {
            retryDelay = NormalizeRetryDelay(delta);
            return true;
        }

        if (response.Headers.RetryAfter?.Date is DateTimeOffset retryAt)
        {
            retryDelay = NormalizeRetryDelay(retryAt - DateTimeOffset.UtcNow);
            return true;
        }

        if (hasExhaustedPrimaryLimit &&
            TryGetInt64Header(response, "X-RateLimit-Reset", out long resetSeconds))
        {
            try
            {
                retryDelay = NormalizeRetryDelay(
                    DateTimeOffset.FromUnixTimeSeconds(resetSeconds) - DateTimeOffset.UtcNow + TimeSpan.FromSeconds(1));
                return true;
            }
            catch (ArgumentOutOfRangeException)
            {
                // The reset time is out of range, so the default delay below is used instead.
            }
        }

        retryDelay = GitHubRetryPolicy.DefaultSecondaryRateLimitDelay;
        return true;
    }

    public static bool TryGetInt64Header(HttpResponseMessage response, string name, out long value)
    {
        value = 0;
        return response.Headers.TryGetValues(name, out IEnumerable<string>? values) &&
            long.TryParse(values.FirstOrDefault(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }

    private static TimeSpan NormalizeRetryDelay(TimeSpan retryDelay) =>
        retryDelay < TimeSpan.Zero ? TimeSpan.Zero : retryDelay;

    private static bool IsRateLimitMessage(string message) =>
        message.Contains("rate limit", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("abuse detection", StringComparison.OrdinalIgnoreCase);
}
