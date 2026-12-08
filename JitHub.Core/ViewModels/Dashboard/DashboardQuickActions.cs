using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.Input;
using JitHub.Core.Services.Telemetry;
using JitHub.Core.ViewModels.Activities;

namespace JitHub.Core.ViewModels.Dashboard;

/// <summary>
/// Home's quick actions. Each one reports that it started, then whether the app
/// accepted it, or that it failed.
/// </summary>
internal static class DashboardQuickActions
{
    public static IEnumerable<DashboardQuickActionItem> Create(IDashboardNavigator navigator, DashboardPageTelemetry telemetry)
    {
        yield return Create(
            "new_repository",
            DashboardPageText.Get("Dashboard/QuickAction/NewRepository", "New Repository"),
            DashboardPageText.Get("Dashboard/QuickAction/NewRepositoryDescription", "Create a repository"),
            "\uE8F4",
            ActivityCardTone.Success,
            navigator.TryOpenNewRepositoryModal,
            telemetry);
        yield return Create(
            "search_repositories",
            DashboardPageText.Get("Dashboard/QuickAction/SearchRepositories", "Search Repositories"),
            DashboardPageText.Get("Dashboard/QuickAction/SearchRepositoriesDescription", "Find repositories"),
            "\uE721",
            ActivityCardTone.Accent,
            () =>
            {
                navigator.FocusCommandSearch();
                return true;
            },
            telemetry);
        yield return Create(
            "manage_repositories",
            DashboardPageText.Get("Dashboard/QuickAction/ManageRepositories", "Manage Repositories"),
            DashboardPageText.Get("Dashboard/QuickAction/ManageRepositoriesDescription", "Open repository management"),
            "\uE8B7",
            ActivityCardTone.Gold,
            navigator.TryOpenManageRepositories,
            telemetry);
        yield return Create(
            "my_issues",
            DashboardPageText.Get("Dashboard/QuickAction/MyIssues", "My Issues"),
            DashboardPageText.Get("Dashboard/QuickAction/MyIssuesDescription", "Issues involving you"),
            "\uE8A5",
            ActivityCardTone.Warning,
            navigator.TryOpenMyIssuesPage,
            telemetry);
        yield return Create(
            "my_pull_requests",
            DashboardPageText.Get("Dashboard/QuickAction/MyPullRequests", "My Pull Requests"),
            DashboardPageText.Get("Dashboard/QuickAction/MyPullRequestsDescription", "Pull requests involving you"),
            "\uE8EE",
            ActivityCardTone.Purple,
            navigator.TryOpenMyPullRequestsPage,
            telemetry);
    }

    private static DashboardQuickActionItem Create(
        string id,
        string title,
        string subtitle,
        string glyph,
        ActivityCardTone tone,
        Func<bool> action,
        DashboardPageTelemetry telemetry) =>
        new()
        {
            Id = id,
            Title = title,
            Subtitle = subtitle,
            Glyph = glyph,
            Tone = tone,
            Command = new RelayCommand(() => Run(id, action, telemetry))
        };

    private static void Run(string id, Func<bool> action, DashboardPageTelemetry telemetry)
    {
        telemetry.TrackQuickAction(id, TelemetryTaxonomy.Results.Started);
        try
        {
            bool accepted = action();
            telemetry.TrackQuickAction(id, TelemetryTaxonomy.NavigationResult(accepted));
        }
        catch
        {
            telemetry.TrackQuickAction(id, TelemetryTaxonomy.Results.Error);
            throw;
        }
    }
}
