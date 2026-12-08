using JitHub.Core.Models.GitHub.Activities;
using JitHub.Core.Models.GitHub.Notifications;
using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.Models.GitHub.Users;
using JitHub.Core.Services.Dashboard;
using JitHub.Core.Services.GitHub.Caching;

namespace JitHub.Core.Tests.TestSupport.Dashboard;

/// <summary>Builds Home dashboard snapshots, sections and the GitHub items in them.</summary>
internal static class DashboardTestData
{
    public static GitHubUser User(string login = "octocat", string? name = "Mona", long id = 42) =>
        new() { Id = id, Login = login, Name = name };

    public static GitHubRepository Repository(string fullName, long id = 0)
    {
        string[] parts = fullName.Split('/', 2);
        return new GitHubRepository
        {
            Id = id,
            Name = parts.Length == 2 ? parts[1] : fullName,
            FullName = fullName,
            Owner = new GitHubRepositoryOwner { Login = parts.Length == 2 ? parts[0] : string.Empty }
        };
    }

    /// <summary>Builds repositories named owner/repo-1 to owner/repo-<paramref name="count"/>.</summary>
    public static GitHubRepository[] RepositoryList(int count, string prefix = "owner/repo") =>
        Enumerable.Range(1, count).Select(index => Repository($"{prefix}-{index}", index)).ToArray();

    public static GitHubActivityEvent Activity(string id, string repository = "owner/repository") =>
        new()
        {
            Id = id,
            Type = "PublicEvent",
            Actor = new GitHubActor { Login = "octocat" },
            Repo = new GitHubActivityRepository { Name = repository },
            CreatedAt = DateTimeOffset.UtcNow,
            EnrichedPayload = new PublicEventPayload()
        };

    /// <summary>Builds activity events with ids event-1 to event-<paramref name="count"/>.</summary>
    public static GitHubActivityEvent[] ActivityList(int count) =>
        Enumerable.Range(1, count).Select(static index => Activity($"event-{index}")).ToArray();

    public static DashboardMetricItem Metric(string label, string value, string id = "") =>
        new(label, value, $"{label} caption", "glyph", CacheState.Fresh, id);

    public static GitHubNotificationThread Notification(
        string id,
        bool unread = true,
        string? type = "Issue",
        string? title = null,
        string? reason = "subscribed",
        string repository = "owner/repository",
        DateTimeOffset? updatedAt = null) => new()
        {
            Id = id,
            Unread = unread,
            Reason = reason!,
            Subject = new GitHubNotificationSubject { Title = title ?? $"Notification {id}", Type = type! },
            Repository = new GitHubRepository { FullName = repository },
            UpdatedAt = updatedAt
        };

    /// <summary>Builds unread notifications with ids 1 to <paramref name="count"/>.</summary>
    public static GitHubNotificationThread[] NotificationList(int count) =>
        Enumerable.Range(1, count).Select(static index => Notification(index.ToString())).ToArray();

    public static DashboardSectionResult<T> Section<T>(
        T value,
        CacheState cacheState = CacheState.Fresh,
        bool refreshing = false,
        string? error = null,
        bool reconnect = false,
        DateTimeOffset? fetchedAt = null)
        where T : class =>
        new(
            value,
            cacheState,
            fetchedAt ?? DateTimeOffset.UtcNow,
            null,
            IsRefreshInProgress: refreshing,
            ErrorMessage: error,
            RequiresReconnect: reconnect);

    /// <summary>Builds a snapshot. Each section left out is empty and fresh.</summary>
    public static DashboardHomeSnapshot Snapshot(
        GitHubUser? user = null,
        DashboardSectionResult<DashboardMetricItem[]>? metrics = null,
        DashboardSectionResult<GitHubRepository[]>? repositories = null,
        DashboardSectionResult<GitHubActivityEvent[]>? activity = null,
        DashboardSectionResult<GitHubNotificationThread[]>? notifications = null,
        DashboardSectionResult<GitHubRepository[]>? recommendations = null) =>
        new(
            user,
            metrics ?? Section<DashboardMetricItem[]>([]),
            repositories ?? Section<GitHubRepository[]>([]),
            activity ?? Section<GitHubActivityEvent[]>([]),
            notifications ?? Section<GitHubNotificationThread[]>([]),
            recommendations ?? Section<GitHubRepository[]>([]));
}
