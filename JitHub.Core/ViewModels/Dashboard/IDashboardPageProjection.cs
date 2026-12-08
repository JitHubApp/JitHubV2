namespace JitHub.Core.ViewModels.Dashboard;

/// <summary>
/// The Home page state that <see cref="DashboardRefresher"/>,
/// <see cref="DashboardSnapshotProjector"/> and <see cref="DashboardNotificationList"/>
/// set: the status lines, the loading and empty flags, and the reconnect banner.
/// </summary>
internal interface IDashboardPageProjection
{
    bool IsDashboardRefreshing { get; set; }

    string DashboardStatusText { get; set; }

    string GreetingText { get; set; }

    string UserStatusText { get; set; }

    string ActivityStatusText { get; set; }

    string RepositoryStatusText { get; set; }

    string RecommendationStatusText { get; set; }

    string RecommendationEmptyStateMessage { get; set; }

    string NotificationStatusText { get; set; }

    string ReconnectBannerText { get; set; }

    bool IsReconnectBannerVisible { get; set; }

    bool IsActivityLoading { get; set; }

    bool IsRepositoryLoading { get; set; }

    bool IsRecommendationLoading { get; set; }

    bool IsNotificationLoading { get; set; }

    bool AreActivityItemsVisible { get; set; }

    bool IsActivityEmptyStateVisible { get; set; }

    bool AreRepositoriesVisible { get; set; }

    bool IsRepositoriesEmptyStateVisible { get; set; }

    bool AreRecommendationsVisible { get; set; }

    bool IsRecommendationsEmptyStateVisible { get; set; }

    bool AreNotificationsVisible { get; set; }

    bool IsNotificationsEmptyStateVisible { get; set; }

    /// <summary>Tells bindings to read the repository widget's title again after a snapshot.</summary>
    void RaiseRepositoryWidgetTitleChanged();
}
