using JitHub.Core.Services.Dashboard;

namespace JitHub.Core.ViewModels.Dashboard;

/// <summary>The title, icon and height of each Home widget.</summary>
internal static class DashboardWidgetCatalog
{
    public static string Title(string id) => id switch
    {
        DashboardWidgetIds.RecentActivity => DashboardPageText.Get("Dashboard/Widget/RecentActivity", "Recent activity"),
        DashboardWidgetIds.Repositories => DashboardPageText.Get("Dashboard/Widget/RecentRepositories", "Recent repositories"),
        DashboardWidgetIds.QuickActions => DashboardPageText.Get("Dashboard/Widget/QuickActions", "Quick actions"),
        DashboardWidgetIds.Overview => DashboardPageText.Get("Dashboard/Widget/Overview", "Overview"),
        DashboardWidgetIds.RecommendedRepositories => DashboardPageText.Get("Dashboard/Widget/RecommendedRepositories", "Recommended repositories"),
        DashboardWidgetIds.Notifications => DashboardPageText.Get("Dashboard/Widget/Notifications", "Notifications"),
        _ => DashboardPageText.Get("Dashboard/Widget/Fallback", "Widget")
    };

    /// <summary>No widget has a subtitle yet.</summary>
    public static string Subtitle(string id) => string.Empty;

    public static string Glyph(string id) => id switch
    {
        DashboardWidgetIds.RecentActivity => "\uE9D9",
        DashboardWidgetIds.Repositories => "\uE8B7",
        DashboardWidgetIds.QuickActions => "\uE8A7",
        DashboardWidgetIds.Overview => "\uE9D2",
        DashboardWidgetIds.RecommendedRepositories => "\uE734",
        DashboardWidgetIds.Notifications => "\uEA8F",
        _ => "\uE8A7"
    };

    public static double Height(string id) => id switch
    {
        DashboardWidgetIds.RecentActivity => 430,
        DashboardWidgetIds.Repositories => 370,
        DashboardWidgetIds.QuickActions => 220,
        DashboardWidgetIds.Overview => 300,
        DashboardWidgetIds.RecommendedRepositories => 380,
        DashboardWidgetIds.Notifications => 300,
        _ => 260
    };
}
