using System;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JitHub.Core.Models.GitHub.Activities;
using JitHub.Core.Models.GitHub.Notifications;
using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.Services.Accounts;
using JitHub.Core.Services.Authentication;
using JitHub.Core.Services.Dashboard;
using JitHub.Core.Services.Notifications;
using JitHub.Core.Services.Telemetry;
using JitHub.Core.ViewModels.Activities;
using JitHub.Core.ViewModels.Collections;

namespace JitHub.Core.ViewModels.Dashboard;

/// <summary>
/// The Home dashboard page: the binding surface over its widget layout, sections and
/// commands. Loading, showing snapshots and editing the layout live in the classes it
/// composes.
/// </summary>
[WinRT.GeneratedBindableCustomProperty]
public sealed partial class DashboardPageViewModel : ObservableObject, IDashboardPageProjection
{
    private readonly IAuthService _authService;
    private readonly IDashboardNavigator _navigator;
    private readonly DashboardPageTelemetry _telemetry;
    private readonly DashboardWidgetBoard _widgets;
    private readonly DashboardWidgetCustomizer _customizer;
    private readonly DashboardNotificationList _notifications;
    private readonly DashboardSnapshotProjector _sections;
    private readonly DashboardRefresher _refresher;

    public DashboardPageViewModel(
        IAuthService authService,
        IAccountService accountService,
        IGitHubDashboardQueryService dashboardQueryService,
        IDashboardWidgetLayoutService widgetLayoutService,
        ITelemetryService telemetryService,
        IDashboardNavigator navigator,
        NotificationInboxState notificationInboxState,
        IGitHubNotificationQueryService notificationQueryService)
    {
        _authService = authService;
        _navigator = navigator;
        _telemetry = new DashboardPageTelemetry(telemetryService);
        DashboardAccountSession account = new(authService, accountService);
        _notifications = new DashboardNotificationList(
            this,
            account,
            notificationInboxState,
            notificationQueryService,
            navigator,
            _telemetry);
        _widgets = new DashboardWidgetBoard(this, widgetLayoutService, navigator, _telemetry);
        _customizer = new DashboardWidgetCustomizer(widgetLayoutService, _telemetry);

        RefreshCommand = new AsyncRelayCommand(RefreshDashboardAsync);
        ReconnectCommand = new AsyncRelayCommand(ReconnectAsync);
        NavigateActivityTargetCommand = new RelayCommand<ActivityNavigationTarget>(NavigateActivityTarget);
        OpenSideRailCommand = new RelayCommand(OpenSideRail);
        CloseSideRailCommand = new RelayCommand(CloseSideRail);
        OpenCustomizeCommand = new RelayCommand(OpenCustomize);
        SaveCustomizeCommand = new RelayCommand(SaveCustomize);
        CancelCustomizeCommand = new RelayCommand(CancelCustomize);
        ResetCustomizeCommand = new RelayCommand(ResetCustomize);

        _sections = new DashboardSnapshotProjector(this, _notifications, navigator, _telemetry, NavigateActivityTargetCommand);
        _refresher = new DashboardRefresher(
            this,
            authService,
            account,
            dashboardQueryService,
            notificationInboxState,
            _sections,
            _telemetry);
        QuickActions = new ObservableCollection<DashboardQuickActionItem>(DashboardQuickActions.Create(navigator, _telemetry));
        _widgets.Rebuild();
    }

    public KeyedObservableCollection<DashboardMetricViewItem, DashboardMetricItem> Metrics => _sections.Metrics;

    public KeyedObservableCollection<ActivityCardViewModel, GitHubActivityEvent> RecentActivity => _sections.RecentActivity;

    public KeyedObservableCollection<ActivityCardViewModel, ActivityCardViewModel> RecentActivityPreview => _sections.RecentActivityPreview;

    public KeyedObservableCollection<DashboardRepositoryCardItem, GitHubRepository> RecentRepositories => _sections.RecentRepositories;

    public KeyedObservableCollection<DashboardRepositoryCardItem, DashboardRepositoryCardItem> RecentRepositoriesPreview => _sections.RecentRepositoriesPreview;

    public KeyedObservableCollection<DashboardRepositoryCardItem, GitHubRepository> RecommendedRepositories => _sections.RecommendedRepositories;

    public KeyedObservableCollection<DashboardRepositoryCardItem, DashboardRepositoryCardItem> RecommendedRepositoriesPreview => _sections.RecommendedRepositoriesPreview;

    public KeyedObservableCollection<DashboardNotificationItem, GitHubNotificationThread> Notifications => _notifications.Items;

    public KeyedObservableCollection<DashboardNotificationItem, DashboardNotificationItem> NotificationsPreview => _notifications.Preview;

    public ObservableCollection<DashboardQuickActionItem> QuickActions { get; }

    public ObservableCollection<DashboardWidgetViewItem> MainWidgets => _widgets.MainWidgets;

    public ObservableCollection<DashboardWidgetViewItem> SideWidgets => _widgets.SideWidgets;

    public ObservableCollection<DashboardWidgetCustomizeItem> CustomizeItems => _customizer.Items;

    public IAsyncRelayCommand RefreshCommand { get; }

    public IAsyncRelayCommand ReconnectCommand { get; }

    public RelayCommand<ActivityNavigationTarget> NavigateActivityTargetCommand { get; }

    public IRelayCommand OpenSideRailCommand { get; }

    public IRelayCommand CloseSideRailCommand { get; }

    public IRelayCommand OpenCustomizeCommand { get; }

    public IRelayCommand SaveCustomizeCommand { get; }

    public IRelayCommand CancelCustomizeCommand { get; }

    public IRelayCommand ResetCustomizeCommand { get; }

    [ObservableProperty]
    public partial string GreetingText { get; set; } = DashboardPageText.Get("Dashboard/Greeting/Default", "Good afternoon");

    [ObservableProperty]
    public partial string UserStatusText { get; set; } = DashboardPageText.Get("Dashboard/Status/ProfileUnavailable", "GitHub profile details are not available yet.");

    [ObservableProperty]
    public partial string DashboardStatusText { get; set; } = DashboardPageText.Get("Dashboard/Status/Ready", "Home is ready.");

    [ObservableProperty]
    public partial string ActivityStatusText { get; set; } = DashboardPageText.Get("Dashboard/Status/ActivityReady", "Activity is ready.");

    [ObservableProperty]
    public partial string RepositoryStatusText { get; set; } = DashboardPageText.Get("Dashboard/Status/RepositoriesReady", "Repositories are ready.");

    [ObservableProperty]
    public partial string RecommendationStatusText { get; set; } = DashboardPageText.Get("Dashboard/Status/RecommendationsReady", "Recommendations are ready.");

    [ObservableProperty]
    public partial string RecommendationEmptyStateMessage { get; set; } = DashboardPageText.Get("Dashboard/Empty/RecommendationsDescription", "Open or star repositories to improve recommendations.");

    [ObservableProperty]
    public partial string NotificationStatusText { get; set; } = DashboardPageText.Get("Dashboard/Status/NotificationsReady", "Notifications are ready.");

    [ObservableProperty]
    public partial string ReconnectBannerText { get; set; } = DashboardPageText.Get("Dashboard/Status/ReconnectNotifications", "Reconnect GitHub to enable notification access.");

    [ObservableProperty]
    public partial bool IsDashboardRefreshing { get; set; }

    [ObservableProperty]
    public partial bool IsActivityLoading { get; set; }

    [ObservableProperty]
    public partial bool IsRepositoryLoading { get; set; }

    [ObservableProperty]
    public partial bool IsRecommendationLoading { get; set; }

    [ObservableProperty]
    public partial bool IsNotificationLoading { get; set; }

    [ObservableProperty]
    public partial bool AreActivityItemsVisible { get; set; }

    [ObservableProperty]
    public partial bool IsActivityEmptyStateVisible { get; set; } = true;

    [ObservableProperty]
    public partial bool AreRepositoriesVisible { get; set; }

    [ObservableProperty]
    public partial bool IsRepositoriesEmptyStateVisible { get; set; } = true;

    [ObservableProperty]
    public partial bool AreRecommendationsVisible { get; set; }

    [ObservableProperty]
    public partial bool IsRecommendationsEmptyStateVisible { get; set; } = true;

    [ObservableProperty]
    public partial bool AreNotificationsVisible { get; set; }

    [ObservableProperty]
    public partial bool IsNotificationsEmptyStateVisible { get; set; } = true;

    [ObservableProperty]
    public partial bool IsReconnectBannerVisible { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSideRailExpanded))]
    public partial bool IsSideRailCompact { get; set; }

    [ObservableProperty]
    public partial bool IsSideRailDrawerOpen { get; set; }

    [ObservableProperty]
    public partial bool IsCustomizeDialogOpen { get; set; }

    [ObservableProperty]
    public partial double RepositoryCardWidth { get; set; } = 318;

    [ObservableProperty]
    public partial double QuickActionCardWidth { get; set; } = 124;

    public bool IsSideRailExpanded => !IsSideRailCompact;

    public string RecentActivityTitle => DashboardPageText.Get("Dashboard/Widget/RecentActivity", "Recent activity");

    public string RecentRepositoriesTitle => DashboardPageText.Get("Dashboard/Widget/RecentRepositories", "Recent repositories");

    public string RecommendedRepositoriesTitle => DashboardPageText.Get("Dashboard/Widget/RecommendedRepositories", "Recommended repositories");

    public string NotificationsTitle => DashboardPageText.Get("Dashboard/Widget/LatestNotifications", "Latest notifications");

    public string OverviewTitle => DashboardPageText.Get("Dashboard/Widget/Overview", "Overview");

    public string QuickActionsTitle => DashboardPageText.Get("Dashboard/Widget/QuickActions", "Quick actions");

    public string RepositoryWidgetTitle => DashboardPageText.Get("Dashboard/Widget/RecentRepositories", "Recent repositories");

    public string ActivityEmptyStateTitle => DashboardPageText.Get("Dashboard/Empty/ActivityTitle", "No activity available.");

    public string ActivityEmptyStateDescription => DashboardPageText.Get("Dashboard/Empty/ActivityDescription", "Cached activity will appear here after GitHub returns events.");

    public string RepositoriesEmptyStateTitle => DashboardPageText.Get("Dashboard/Empty/RepositoriesTitle", "No repositories available.");

    public string RepositoriesEmptyStateDescription => DashboardPageText.Get("Dashboard/Empty/RepositoriesDescription", "Recent repositories will appear here after GitHub returns them.");

    public string RecommendationsEmptyStateTitle => DashboardPageText.Get("Dashboard/Empty/RecommendationsTitle", "No recommendations yet.");

    public string RecommendationsEmptyStateDescription => DashboardPageText.Get("Dashboard/Empty/RecommendationsSignals", "Recommendations need recent or starred repository signals.");

    public string NotificationsEmptyStateTitle => DashboardPageText.Get("Dashboard/Empty/NotificationsTitle", "No notifications.");

    public string NotificationsEmptyStateDescription => DashboardPageText.Get("Dashboard/Empty/NotificationsDescription", "Unread GitHub notifications will appear here.");

    public Task InitializeAsync(CancellationToken cancellationToken = default) =>
        _refresher.InitializeAsync(cancellationToken);

    public Task RefreshDashboardAsync(CancellationToken cancellationToken = default) =>
        _refresher.RefreshAsync(cancellationToken);

    public Task RefreshRecentRepositoriesAsync() => RefreshDashboardAsync();

    public Task RefreshActivityAsync() => RefreshDashboardAsync();

    public void NotifyStarLibraryChanged(string userId) => _refresher.NotifyStarLibraryChanged(userId);

    public void SignOut()
    {
        _authService.SignOut();
    }

    public void ApplySharedNotificationReadStates() => _notifications.ApplySharedReadStates();

    public void SetCompactSideRail(bool compact)
    {
        IsSideRailCompact = compact;
        if (!compact)
        {
            IsSideRailDrawerOpen = false;
        }
    }

    /// <summary>
    /// Fits the cards to the main rail: two repository columns from 560 pixels of
    /// content, which also shows four recent repositories instead of two.
    /// </summary>
    public void SetDashboardCardWidths(double mainRailWidth)
    {
        double contentWidth = Math.Max(240, mainRailWidth - 36);
        int repositoryColumns = contentWidth >= 560 ? 2 : 1;
        double repositoryGap = repositoryColumns > 1 ? 10 : 0;
        RepositoryCardWidth = Math.Floor((contentWidth - repositoryGap) / repositoryColumns);
        _sections.SetRepositoryPreviewLimit(repositoryColumns > 1 ? 4 : 2);

        QuickActionCardWidth = repositoryColumns > 1
            ? Math.Clamp(Math.Floor(contentWidth / Math.Max(1, QuickActions.Count)) - 8, 104, 124)
            : 124;
    }

    void IDashboardPageProjection.RaiseRepositoryWidgetTitleChanged() =>
        OnPropertyChanged(nameof(RepositoryWidgetTitle));

    private void OpenSideRail()
    {
        if (IsSideRailDrawerOpen)
        {
            IsSideRailDrawerOpen = false;
            return;
        }

        IsSideRailDrawerOpen = true;
        _telemetry.TrackSideRailOpened();
    }

    private void CloseSideRail()
    {
        IsSideRailDrawerOpen = false;
    }

    private void OpenCustomize()
    {
        _customizer.Stage(_widgets.Layout);
        IsCustomizeDialogOpen = true;
        _telemetry.TrackCustomizeOpened();
    }

    private void SaveCustomize()
    {
        _widgets.Save(_customizer.CreateLayout());
        IsCustomizeDialogOpen = false;
        _telemetry.TrackCustomizeSaved();
    }

    private void CancelCustomize()
    {
        IsCustomizeDialogOpen = false;
    }

    private void ResetCustomize()
    {
        _customizer.StageDefault();
        _telemetry.TrackCustomizeReset();
    }

    private async Task ReconnectAsync()
    {
        _telemetry.TrackReconnect(TelemetryTaxonomy.Results.Started);
        try
        {
            await _authService.Authenticate();
            _telemetry.TrackReconnect(TelemetryTaxonomy.Results.Success);
        }
        catch (OperationCanceledException)
        {
            _telemetry.TrackReconnect(TelemetryTaxonomy.Results.Cancelled);
            throw;
        }
        catch
        {
            _telemetry.TrackReconnect(TelemetryTaxonomy.Results.Error);
            throw;
        }
    }

    private void NavigateActivityTarget(ActivityNavigationTarget? target)
    {
        if (DashboardActivityTargets.TryGetRepository(target, out GitHubRepository? repository))
        {
            _navigator.OpenActivityTarget(repository, target);
        }
    }
}
