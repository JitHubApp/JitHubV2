using System;
using System.Windows.Input;
using JitHub.Core.Services.Dashboard;

namespace JitHub.Core.ViewModels.Dashboard;

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class DashboardWidgetViewItem
{
    public string Id { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string Subtitle { get; set; } = string.Empty;

    public string Glyph { get; set; } = "\uE8A7";

    public double Height { get; set; }

    public DashboardPageViewModel Dashboard { get; set; } = null!;

    public ICommand? ViewAllCommand { get; set; }

    public string AutomationId => $"DashboardWidget_{Id}";

    public string ViewAllAutomationId => $"DashboardWidgetViewAll_{Id}";

    public string ViewAllText => Id switch
    {
        DashboardWidgetIds.RecentActivity => "View all activities ->",
        DashboardWidgetIds.Repositories => "View all repositories ->",
        DashboardWidgetIds.Overview => "View profile ->",
        DashboardWidgetIds.RecommendedRepositories => "View all recommendations ->",
        DashboardWidgetIds.Notifications => "View all notifications ->",
        _ => "View all ->"
    };

    public bool IsRecentActivity => string.Equals(Id, DashboardWidgetIds.RecentActivity, StringComparison.Ordinal);

    public bool IsRepositories => string.Equals(Id, DashboardWidgetIds.Repositories, StringComparison.Ordinal);

    public bool IsQuickActions => string.Equals(Id, DashboardWidgetIds.QuickActions, StringComparison.Ordinal);

    public bool IsOverview => string.Equals(Id, DashboardWidgetIds.Overview, StringComparison.Ordinal);

    public bool IsRecommendedRepositories => string.Equals(Id, DashboardWidgetIds.RecommendedRepositories, StringComparison.Ordinal);

    public bool IsNotifications => string.Equals(Id, DashboardWidgetIds.Notifications, StringComparison.Ordinal);

    public bool HasViewAll => IsNotifications;
}
