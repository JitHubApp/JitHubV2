using System.Linq;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using JitHub.Core.Models.GitHub.Activities;
using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.Models.GitHub.Users;
using JitHub.Core.Services.Dashboard;
using JitHub.Core.ViewModels.Activities;
using JitHub.Core.ViewModels.Collections;

namespace JitHub.Core.ViewModels.Dashboard;

/// <summary>
/// Shows a Home snapshot: the greeting, overview metrics, repositories, activity and
/// notifications, and the shorter previews of each. A section that fails with nothing
/// new keeps the items it already shows.
/// </summary>
internal sealed class DashboardSnapshotProjector
{
    private const int ActivityPreviewCount = 4;
    private const int RecommendationPreviewCount = 4;

    private readonly IDashboardPageProjection _page;
    private readonly DashboardNotificationList _notifications;
    private readonly IDashboardNavigator _navigator;
    private readonly DashboardPageTelemetry _telemetry;
    private readonly ICommand _activityTargetCommand;
    private int _repositoryPreviewLimit = 4;

    public DashboardSnapshotProjector(
        IDashboardPageProjection page,
        DashboardNotificationList notifications,
        IDashboardNavigator navigator,
        DashboardPageTelemetry telemetry,
        ICommand activityTargetCommand)
    {
        _page = page;
        _notifications = notifications;
        _navigator = navigator;
        _telemetry = telemetry;
        _activityTargetCommand = activityTargetCommand;
    }

    public KeyedObservableCollection<DashboardMetricViewItem, DashboardMetricItem> Metrics { get; } = [];

    public KeyedObservableCollection<ActivityCardViewModel, GitHubActivityEvent> RecentActivity { get; } = [];

    public KeyedObservableCollection<ActivityCardViewModel, ActivityCardViewModel> RecentActivityPreview { get; } = [];

    public KeyedObservableCollection<DashboardRepositoryCardItem, GitHubRepository> RecentRepositories { get; } = [];

    public KeyedObservableCollection<DashboardRepositoryCardItem, DashboardRepositoryCardItem> RecentRepositoriesPreview { get; } = [];

    public KeyedObservableCollection<DashboardRepositoryCardItem, GitHubRepository> RecommendedRepositories { get; } = [];

    public KeyedObservableCollection<DashboardRepositoryCardItem, DashboardRepositoryCardItem> RecommendedRepositoriesPreview { get; } = [];

    /// <summary>Whether any section shows items, so a refresh can keep them in view.</summary>
    public bool HasAnyContent =>
        Metrics.Count > 0 ||
        RecentActivity.Count > 0 ||
        RecentRepositories.Count > 0 ||
        RecommendedRepositories.Count > 0 ||
        _notifications.Items.Count > 0;

    /// <summary>Shows <paramref name="snapshot"/>, section by section, then the previews and the page status.</summary>
    public void Apply(DashboardHomeSnapshot snapshot, long notificationGeneration)
    {
        ApplyUser(snapshot.User);
        ApplyMetrics(snapshot.Metrics);
        ApplyRepositories(snapshot.RecentRepositories, RecentRepositories, isRecommendation: false);
        ApplyActivity(snapshot.RecentActivity);
        _notifications.Apply(snapshot.Notifications, notificationGeneration);
        ApplyRepositories(snapshot.RecommendedRepositories, RecommendedRepositories, isRecommendation: true);
        RefreshPreviews();
        _page.RaiseRepositoryWidgetTitleChanged();

        _page.IsReconnectBannerVisible = snapshot.Notifications.RequiresReconnect;
        _page.ReconnectBannerText = snapshot.Notifications.RequiresReconnect
            ? DashboardPageText.Get("Dashboard/Status/ReconnectNotifications", "Reconnect GitHub to enable notification access.")
            : string.Empty;
        _page.DashboardStatusText = DashboardPageText.DashboardStatus(snapshot);
    }

    /// <summary>Shows each section as loading only while it has no items to keep in view.</summary>
    public void SetLoadingStates(bool isLoading)
    {
        _page.IsActivityLoading = isLoading && RecentActivity.Count == 0;
        _page.IsRepositoryLoading = isLoading && RecentRepositories.Count == 0;
        _page.IsRecommendationLoading = isLoading && RecommendedRepositories.Count == 0;
        _page.IsNotificationLoading = isLoading && _notifications.Items.Count == 0;
    }

    /// <summary>Sets how many recent repositories the preview shows, refreshing the previews when it changes.</summary>
    public void SetRepositoryPreviewLimit(int limit)
    {
        if (_repositoryPreviewLimit != limit)
        {
            _repositoryPreviewLimit = limit;
            RefreshPreviews();
        }
    }

    private void RefreshPreviews()
    {
        RecentActivityPreview.ApplySnapshot(
            RecentActivity.Take(ActivityPreviewCount),
            DashboardItemKeys.Activity,
            DashboardItemKeys.Activity,
            static item => item);
        RecentRepositoriesPreview.ApplySnapshot(
            RecentRepositories.Take(_repositoryPreviewLimit),
            DashboardItemKeys.RepositoryCard,
            DashboardItemKeys.RepositoryCard,
            static item => item);
        RecommendedRepositoriesPreview.ApplySnapshot(
            RecommendedRepositories.Take(RecommendationPreviewCount),
            DashboardItemKeys.RepositoryCard,
            DashboardItemKeys.RepositoryCard,
            static item => item);
        _notifications.RefreshPreview();
    }

    private void ApplyUser(GitHubUser? user)
    {
        _page.GreetingText = DashboardPageText.Greeting(user);
        _page.UserStatusText = DashboardPageText.UserStatus(user);
    }

    private void ApplyMetrics(DashboardSectionResult<DashboardMetricItem[]> section)
    {
        if (section.Value.Length > 0 || !section.HasError || Metrics.Count == 0)
        {
            Metrics.ApplySnapshot(
                section.Value,
                static item => item.Label,
                static item => item.Label,
                static item => new DashboardMetricViewItem { Metric = item },
                static (item, snapshot) =>
                {
                    if (item.Metric == snapshot)
                    {
                        return false;
                    }

                    item.Metric = snapshot;
                    return true;
                });
        }

        _telemetry.TrackSection("overview", section.CacheState, section.HasError ? "error" : "success");
    }

    private void ApplyRepositories(
        DashboardSectionResult<GitHubRepository[]> section,
        KeyedObservableCollection<DashboardRepositoryCardItem, GitHubRepository> target,
        bool isRecommendation)
    {
        if (section.Value.Length > 0 || !section.HasError || target.Count == 0)
        {
            string source = isRecommendation ? "recommendations" : "recent_repositories";
            target.ApplySnapshot(
                section.Value,
                DashboardItemKeys.Repository,
                item => DashboardItemKeys.Repository(item.Repository),
                repository => CreateRepositoryCard(repository, source),
                static (item, repository) =>
                {
                    if (ReferenceEquals(item.Repository, repository))
                    {
                        return false;
                    }

                    item.Repository = repository;
                    return true;
                });
        }

        bool hasItems = target.Count > 0;
        if (isRecommendation)
        {
            _page.AreRecommendationsVisible = hasItems;
            _page.IsRecommendationsEmptyStateVisible = !hasItems;
            _page.RecommendationStatusText = DashboardPageText.SectionStatus(
                section,
                target.Count,
                DashboardPageText.Get("Dashboard/Entity/Recommendation", "recommendation"),
                DashboardPageText.Get("Dashboard/Entity/Recommendations", "recommendations"));
            _page.RecommendationEmptyStateMessage = section.HasError
                ? DashboardPageText.Get("Dashboard/Status/RecommendationsOffline", "Recommendations are unavailable while GitHub is offline.")
                : DashboardPageText.Get("Dashboard/Empty/RecommendationsDescription", "Open or star repositories to improve recommendations.");
            _telemetry.TrackSection("recommendations", section.CacheState, section.HasError ? "error" : "success");
        }
        else
        {
            _page.AreRepositoriesVisible = hasItems;
            _page.IsRepositoriesEmptyStateVisible = !hasItems;
            _page.RepositoryStatusText = DashboardPageText.SectionStatus(
                section,
                target.Count,
                DashboardPageText.Get("Dashboard/Entity/Repository", "repository"),
                DashboardPageText.Get("Dashboard/Entity/Repositories", "repositories"));
            _telemetry.TrackSection("repositories", section.CacheState, section.HasError ? "error" : "success");
        }
    }

    /// <summary>
    /// Shows the section's events as cards. An event without an id gets a different key
    /// for its snapshot than for its card, so its card is removed in the same pass.
    /// </summary>
    private void ApplyActivity(DashboardSectionResult<GitHubActivityEvent[]> section)
    {
        if (section.Value.Length > 0 || !section.HasError || RecentActivity.Count == 0)
        {
            RecentActivity.ApplySnapshot(
                section.Value,
                DashboardActivityMerger.CreateStableActivityId,
                DashboardItemKeys.Activity,
                activityEvent => ActivityCardViewModelFactory.Create(activityEvent, _activityTargetCommand));
        }

        _page.AreActivityItemsVisible = RecentActivity.Count > 0;
        _page.IsActivityEmptyStateVisible = RecentActivity.Count == 0;
        _page.ActivityStatusText = DashboardPageText.SectionStatus(
            section,
            RecentActivity.Count,
            DashboardPageText.Get("Dashboard/Entity/ActivityItem", "activity item"),
            DashboardPageText.Get("Dashboard/Entity/ActivityItems", "activity items"));
        _telemetry.TrackSection("activity", section.CacheState, section.HasError ? "error" : "success");
    }

    /// <summary>A card that opens the repository it was created for, even after an in-place update.</summary>
    private DashboardRepositoryCardItem CreateRepositoryCard(GitHubRepository repository, string source)
    {
        return new DashboardRepositoryCardItem
        {
            Repository = repository,
            Command = new RelayCommand(() =>
            {
                _telemetry.TrackRepositoryOpened(source);
                _navigator.OpenRepository(repository);
            })
        };
    }
}
