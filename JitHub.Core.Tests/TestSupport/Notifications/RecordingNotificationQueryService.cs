using JitHub.Core.Models.GitHub.Notifications;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.Notifications;

namespace JitHub.Core.Tests.TestSupport.Notifications;

/// <summary>
/// A notification query service whose answers come from the test, and which records every
/// request. Handlers may run on any thread, so the records are safe to read while work runs.
/// </summary>
internal sealed class RecordingNotificationQueryService : IGitHubNotificationQueryService
{
    private readonly object _gate = new();
    private readonly List<NotificationPageRequest> _pageRequests = [];
    private readonly List<string> _threadRequests = [];

    /// <summary>Gets or sets the answer to each page request. By default every page is empty.</summary>
    public Func<NotificationPageRequest, CancellationToken, Task<CachedResult<GitHubNotificationThread[]>>> Page { get; set; } =
        static (_, _) => Task.FromResult(NotificationTestData.Result());

    /// <summary>Gets or sets a thread's current subscription. By default the user follows it.</summary>
    public Func<CancellationToken, Task<GitHubNotificationSubscription?>> Subscription { get; set; } =
        static _ => Task.FromResult<GitHubNotificationSubscription?>(NotificationTestData.Subscription(subscribed: true, ignored: false));

    public Func<CancellationToken, Task> MarkRead { get; set; } = static _ => Task.CompletedTask;

    public Func<CancellationToken, Task> MarkAllRead { get; set; } = static _ => Task.CompletedTask;

    public Func<CancellationToken, Task<GitHubNotificationSubscription>> Subscribe { get; set; } =
        static _ => Task.FromResult(NotificationTestData.Subscription(subscribed: true, ignored: false));

    public Func<CancellationToken, Task> Unsubscribe { get; set; } = static _ => Task.CompletedTask;

    public Func<CancellationToken, Task<GitHubNotificationSubscription>> Mute { get; set; } =
        static _ => Task.FromResult(NotificationTestData.Subscription(subscribed: false, ignored: true));

    public Func<CancellationToken, Task<GitHubNotificationSubscription>> Unmute { get; set; } =
        static _ => Task.FromResult(NotificationTestData.Subscription(subscribed: true, ignored: false));

    /// <summary>Gets the page requests, oldest first.</summary>
    public IReadOnlyList<NotificationPageRequest> PageRequests
    {
        get
        {
            lock (_gate)
            {
                return _pageRequests.ToArray();
            }
        }
    }

    /// <summary>
    /// Gets the other requests, oldest first, as "action user thread": "subscription",
    /// "mark-read", "subscribe", "unsubscribe", "mute" or "unmute", and "mark-all-read user".
    /// </summary>
    public IReadOnlyList<string> ThreadRequests
    {
        get
        {
            lock (_gate)
            {
                return _threadRequests.ToArray();
            }
        }
    }

    public void ClearRequests()
    {
        lock (_gate)
        {
            _pageRequests.Clear();
            _threadRequests.Clear();
        }
    }

    public Task<CachedResult<GitHubNotificationThread[]>> GetPageAsync(
        string accessToken,
        string userId,
        NotificationListFilter filter,
        int page,
        int pageSize,
        QueryFetchPolicy fetchPolicy = QueryFetchPolicy.StaleFirst,
        CancellationToken cancellationToken = default)
    {
        NotificationPageRequest request = new(accessToken, userId, filter, page, pageSize, fetchPolicy);
        lock (_gate)
        {
            _pageRequests.Add(request);
        }

        return Page(request, cancellationToken);
    }

    public async Task<CachedResult<GitHubNotificationSubscription>> GetSubscriptionAsync(
        string accessToken,
        string userId,
        string threadId,
        QueryFetchPolicy fetchPolicy = QueryFetchPolicy.StaleFirst,
        CancellationToken cancellationToken = default)
    {
        Record($"subscription {userId} {threadId}");
        GitHubNotificationSubscription? subscription = await Subscription(cancellationToken);
        return new CachedResult<GitHubNotificationSubscription>(
            subscription,
            CacheState.Fresh,
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow.AddMinutes(5));
    }

    public Task MarkAllReadAsync(string accessToken, string userId, CancellationToken cancellationToken = default)
    {
        Record($"mark-all-read {userId}");
        return MarkAllRead(cancellationToken);
    }

    public Task MarkThreadReadAsync(string accessToken, string userId, string threadId, CancellationToken cancellationToken = default)
    {
        Record($"mark-read {userId} {threadId}");
        return MarkRead(cancellationToken);
    }

    public Task<GitHubNotificationSubscription> SubscribeThreadAsync(
        string accessToken,
        string userId,
        string threadId,
        CancellationToken cancellationToken = default)
    {
        Record($"subscribe {userId} {threadId}");
        return Subscribe(cancellationToken);
    }

    public Task UnsubscribeThreadAsync(
        string accessToken,
        string userId,
        string threadId,
        CancellationToken cancellationToken = default)
    {
        Record($"unsubscribe {userId} {threadId}");
        return Unsubscribe(cancellationToken);
    }

    public Task<GitHubNotificationSubscription> MuteThreadAsync(
        string accessToken,
        string userId,
        string threadId,
        CancellationToken cancellationToken = default)
    {
        Record($"mute {userId} {threadId}");
        return Mute(cancellationToken);
    }

    public Task<GitHubNotificationSubscription> UnmuteThreadAsync(
        string accessToken,
        string userId,
        string threadId,
        CancellationToken cancellationToken = default)
    {
        Record($"unmute {userId} {threadId}");
        return Unmute(cancellationToken);
    }

    private void Record(string request)
    {
        lock (_gate)
        {
            _threadRequests.Add(request);
        }
    }
}
