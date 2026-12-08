using JitHub.Core.Models.GitHub.Notifications;
using JitHub.Core.Models.GitHub.Users;
using JitHub.Core.Services.Dashboard;
using JitHub.Core.Services.Localization;

namespace JitHub.Core.ViewModels.Dashboard;

/// <summary>
/// The Home dashboard's text. Each value is read from the app resources when it is
/// asked for, with the English text as the fallback.
/// </summary>
internal static class DashboardPageText
{
    public static string Get(string key, string fallback) =>
        LocalizedResourceText.GetString(key, fallback);

    public static string Format(string key, string fallback, params object?[] args) =>
        LocalizedResourceText.Format(key, fallback, args);

    /// <summary>The greeting, using the name, then the login, then "developer".</summary>
    public static string Greeting(GitHubUser? user)
    {
        string displayName = string.IsNullOrWhiteSpace(user?.Name)
            ? user?.Login ?? Get("Dashboard/Greeting/DeveloperFallback", "developer")
            : user!.Name!;
        return Format("Dashboard/Greeting/NamedFormat", "Good afternoon, {0}", displayName);
    }

    /// <summary>Who is signed in, or that the profile is not loaded yet.</summary>
    public static string UserStatus(GitHubUser? user) =>
        string.IsNullOrWhiteSpace(user?.Login)
            ? Get("Dashboard/Status/ProfileUnavailable", "GitHub profile details are not available yet.")
            : string.IsNullOrWhiteSpace(user.Name)
                ? Format("Dashboard/Status/SignedInLoginFormat", "Signed in as @{0}.", user.Login)
                : Format("Dashboard/Status/SignedInNameFormat", "Signed in as {0} (@{1}).", user.Name, user.Login);

    /// <summary>The page status after a snapshot: cached while any section refreshes, otherwise current.</summary>
    public static string DashboardStatus(DashboardHomeSnapshot snapshot)
    {
        if (snapshot.RecentActivity.IsRefreshInProgress ||
            snapshot.RecentRepositories.IsRefreshInProgress ||
            snapshot.RecommendedRepositories.IsRefreshInProgress ||
            snapshot.Notifications.IsRefreshInProgress ||
            snapshot.Metrics.IsRefreshInProgress)
        {
            return Get("Dashboard/Status/ShowingCached", "Showing cached Home data while refreshing.");
        }

        return Get("Dashboard/Status/Current", "Home dashboard is current.");
    }

    /// <summary>A section's status line for the <paramref name="count"/> items it shows.</summary>
    public static string SectionStatus<T>(
        DashboardSectionResult<T> section,
        int count,
        string singular,
        string plural)
        where T : class
    {
        string label = count == 1 ? singular : plural;
        if (section.HasError && count > 0)
        {
            return Format("Dashboard/Status/SectionRefreshFailedFormat", "Showing cached {0}. Refresh failed.", label);
        }

        if (section.HasError)
        {
            return Format("Dashboard/Status/SectionLoadFailedFormat", "Could not load {0}.", plural);
        }

        if (section.IsRefreshInProgress)
        {
            return Format("Dashboard/Status/SectionRefreshingFormat", "Showing cached {0} while refreshing.", label);
        }

        return count == 0
            ? Format("Dashboard/Status/SectionEmptyFormat", "No {0} available.", plural)
            : Format("Dashboard/Status/SectionCountFormat", "Showing {0} {1}.", count, label);
    }

    /// <summary>"Type in owner/repo", or just the type when the repository is unknown.</summary>
    public static string NotificationSubtitle(GitHubNotificationThread notification)
    {
        string repo = notification.Repository.FullName;
        string type = string.IsNullOrWhiteSpace(notification.Subject.Type)
            ? "thread"
            : notification.Subject.Type;
        return string.IsNullOrWhiteSpace(repo) ? type : $"{type} in {repo}";
    }

    /// <summary>GitHub's reason with underscores as spaces, or "notification" when there is none.</summary>
    public static string NotificationReason(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return "notification";
        }

        return reason.Replace('_', ' ');
    }

    public static string NotificationGlyph(string? subjectType) => subjectType?.Trim() switch
    {
        "Issue" => "\uE8A5",
        "PullRequest" => "\uE8EE",
        "Commit" => "\uE7C1",
        "Release" => "\uE896",
        _ => "\uE8BD"
    };
}
