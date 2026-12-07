using JitHub.Core.Models.GitHub.Notifications;
using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.Services.GitHub.Caching;

namespace JitHub.Core.Tests.TestSupport.Notifications;

/// <summary>Builds notification threads and page results for tests.</summary>
internal static class NotificationTestData
{
    public static GitHubNotificationThread Thread(
        string id,
        bool unread = true,
        string type = "Issue",
        string? title = null,
        string reason = "subscribed",
        string repository = "owner/repository") => new()
        {
            Id = id,
            Unread = unread,
            Reason = reason,
            Subject = new GitHubNotificationSubject { Title = title ?? $"Notification {id}", Type = type },
            Repository = new GitHubRepository { FullName = repository },
            UpdatedAt = DateTimeOffset.UtcNow
        };

    /// <summary>Builds unread threads with ids <paramref name="first"/> to <paramref name="first"/> + <paramref name="count"/> - 1.</summary>
    public static GitHubNotificationThread[] Threads(int count, int first = 1) =>
        Enumerable.Range(first, count).Select(static index => Thread(index.ToString())).ToArray();

    public static CachedResult<GitHubNotificationThread[]> Result(params GitHubNotificationThread[] threads) =>
        new(
            threads,
            CacheState.Fresh,
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow.AddMinutes(5));

    /// <summary>Builds a cached page whose refresh from GitHub failed with <paramref name="refreshError"/>.</summary>
    public static CachedResult<GitHubNotificationThread[]> Stale(
        Exception refreshError,
        params GitHubNotificationThread[] threads) =>
        new(
            threads,
            CacheState.Stale,
            DateTimeOffset.UtcNow.AddMinutes(-10),
            DateTimeOffset.UtcNow.AddMinutes(-5),
            RefreshError: refreshError);

    /// <summary>Builds a result with no value, as a cache miss that could not be refreshed returns.</summary>
    public static CachedResult<GitHubNotificationThread[]> Empty() =>
        new(null, CacheState.Miss, null, null);

    /// <summary>A page that never arrives. It ends only when <paramref name="cancellationToken"/> is cancelled.</summary>
    public static async Task<CachedResult<GitHubNotificationThread[]>> Pending(CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        throw new InvalidOperationException("An infinite wait ended without being cancelled.");
    }

    public static GitHubNotificationSubscription Subscription(bool subscribed, bool ignored) =>
        new() { Subscribed = subscribed, Ignored = ignored };
}
