using System;
using System.Diagnostics;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Helpers;
using JitHub.Core.Models.GitHub.Users;
using JitHub.Core.Services.Authentication;
using JitHub.Core.Services.Dashboard;
using JitHub.Core.Services.GitHub.Transport;
using JitHub.Core.Services.Notifications;
using JitHub.Core.Services.Telemetry;

namespace JitHub.Core.ViewModels.Dashboard;

/// <summary>
/// Loads Home's snapshot for the signed-in account, one refresh at a time. A star
/// library change asks for one more refresh, which runs once the current one ends.
/// </summary>
internal sealed class DashboardRefresher
{
    private readonly IDashboardPageProjection _page;
    private readonly IAuthService _authService;
    private readonly DashboardAccountSession _account;
    private readonly IGitHubDashboardQueryService _dashboardQueryService;
    private readonly NotificationInboxState _inbox;
    private readonly DashboardSnapshotProjector _sections;
    private readonly DashboardPageTelemetry _telemetry;
    private bool _initialized;
    private bool _starProjectionRefreshPending;

    public DashboardRefresher(
        IDashboardPageProjection page,
        IAuthService authService,
        DashboardAccountSession account,
        IGitHubDashboardQueryService dashboardQueryService,
        NotificationInboxState inbox,
        DashboardSnapshotProjector sections,
        DashboardPageTelemetry telemetry)
    {
        _page = page;
        _authService = authService;
        _account = account;
        _dashboardQueryService = dashboardQueryService;
        _inbox = inbox;
        _sections = sections;
        _telemetry = telemetry;
    }

    /// <summary>Reports that Home opened and loads it, the first time only.</summary>
    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        if (_initialized)
        {
            return;
        }

        _initialized = true;
        _telemetry.TrackOpened();
        await RefreshAsync(cancellationToken);
    }

    /// <summary>
    /// Loads and shows a new snapshot unless a refresh is already running. GitHub and
    /// network failures become status text; cancellation and other failures are rethrown.
    /// </summary>
    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        if (_page.IsDashboardRefreshing)
        {
            return;
        }

        Stopwatch refreshDuration = Stopwatch.StartNew();
        string? token = await _account.GetValidTokenAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(token))
        {
            ReportMissingToken(refreshDuration.Elapsed);
            return;
        }

        _page.IsDashboardRefreshing = true;
        _sections.SetLoadingStates(true);
        _page.DashboardStatusText = _sections.HasAnyContent
            ? DashboardPageText.Get("Dashboard/Status/RefreshingCached", "Refreshing Home while keeping cached sections visible.")
            : DashboardPageText.Get("Dashboard/Status/Loading", "Loading Home dashboard...");
        _telemetry.TrackRefreshStarted();

        try
        {
            await LoadAsync(token, refreshDuration, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            _telemetry.TrackRefreshCompleted(TelemetryTaxonomy.Results.Cancelled, refreshDuration.Elapsed);
            throw;
        }
        catch (GitHubAuthenticationException authError)
        {
            _page.DashboardStatusText = DashboardPageText.Get("Dashboard/Status/AuthenticationInvalid", "GitHub authentication is no longer valid. Please sign in again.");
            _telemetry.TrackRefreshCompleted(TelemetryTaxonomy.Results.AuthError, refreshDuration.Elapsed);
            _authService.HandleAuthenticationFailure(authError);
        }
        catch (Exception ex) when (ex is GitHubApiException or HttpRequestException)
        {
            _page.DashboardStatusText = _sections.HasAnyContent
                ? DashboardPageText.Get("Dashboard/Status/RefreshFailedCached", "Home refresh failed. Showing cached dashboard data.")
                : UserFacingError.For(ex, UserFacingErrorKind.Refresh, "dashboard");
            _telemetry.TrackRefreshCompleted(TelemetryTaxonomy.Results.Error, refreshDuration.Elapsed);
        }
        catch
        {
            _telemetry.TrackRefreshCompleted(TelemetryTaxonomy.Results.Error, refreshDuration.Elapsed);
            throw;
        }
        finally
        {
            _page.IsDashboardRefreshing = false;
            _sections.SetLoadingStates(false);
            if (_starProjectionRefreshPending)
            {
                _telemetry.RunInBackground(RefreshStarProjectionAsync);
            }
        }
    }

    /// <summary>
    /// Asks for a refresh after the signed-in account's star library changed. It runs
    /// now, or when the refresh in progress ends.
    /// </summary>
    public void NotifyStarLibraryChanged(string userId)
    {
        if (!_initialized || string.IsNullOrWhiteSpace(userId))
        {
            return;
        }

        string? token = _account.Token;
        if (string.IsNullOrWhiteSpace(token) ||
            !string.Equals(userId, _account.Partition(token), StringComparison.Ordinal))
        {
            return;
        }

        _starProjectionRefreshPending = true;
        if (!_page.IsDashboardRefreshing)
        {
            _telemetry.RunInBackground(RefreshStarProjectionAsync);
        }
    }

    private async Task LoadAsync(string token, Stopwatch refreshDuration, CancellationToken cancellationToken)
    {
        GitHubUser? user = _authService.AuthenticatedUser ?? await _authService.RefreshAuthenticatedUserAsync();
        string userPartition = _account.Partition(token);
        long notificationGeneration = _inbox.CaptureMutationGeneration(userPartition);
        DashboardHomeSnapshot snapshot = await _dashboardQueryService.GetSnapshotAsync(
            token,
            userPartition,
            user,
            cancellationToken);
        _sections.Apply(snapshot, notificationGeneration);
        _telemetry.TrackRefreshSucceeded(snapshot, refreshDuration.Elapsed);
    }

    /// <summary>Explains why there is no token, and signs out when the session expired.</summary>
    private void ReportMissingToken(TimeSpan elapsed)
    {
        bool offline = _authService.RecoveryState == AuthSessionRecoveryState.Offline;
        _page.DashboardStatusText = offline
            ? DashboardPageText.Get("Dashboard/Status/OfflineRecovery", "You are offline. Try again when connected; your saved GitHub session is kept.")
            : DashboardPageText.Get("Dashboard/Status/AuthenticationUnavailable", "GitHub authentication is no longer available. Please sign in again.");
        _telemetry.TrackRefreshCompleted(TelemetryTaxonomy.Results.AuthError, elapsed);
        if (_authService.RecoveryState == AuthSessionRecoveryState.Expired)
        {
            _authService.SignOut();
        }
    }

    private async Task RefreshStarProjectionAsync()
    {
        if (!_starProjectionRefreshPending || _page.IsDashboardRefreshing)
        {
            return;
        }

        _starProjectionRefreshPending = false;
        await RefreshAsync(CancellationToken.None);
    }
}
