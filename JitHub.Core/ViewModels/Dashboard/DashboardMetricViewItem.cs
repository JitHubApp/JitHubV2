using CommunityToolkit.Mvvm.ComponentModel;
using JitHub.Core.Services.Dashboard;
using JitHub.Core.Services.GitHub.Caching;

namespace JitHub.Core.ViewModels.Dashboard;

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class DashboardMetricViewItem : ObservableObject
{
    [ObservableProperty]
    public partial DashboardMetricItem Metric { get; set; } = new(string.Empty, string.Empty, string.Empty, "\uE8A7", CacheState.Miss);

    public string Label => Metric.Label;

    public string Value => Metric.Value;

    public string Caption => Metric.Caption;

    public string Glyph => Metric.Glyph;

    public string CacheStateText => Metric.CacheState.ToString();

    public string AutomationName => $"{Label}: {Value}";

    public string TransitionId => Metric.Id switch
    {
        DashboardMetricIds.Repositories => "DashboardOverviewMetricRepositories",
        DashboardMetricIds.Issues => "DashboardOverviewMetricIssues",
        DashboardMetricIds.PullRequests => "DashboardOverviewMetricPullRequests",
        DashboardMetricIds.Followers => "DashboardOverviewMetricFollowers",
        _ => string.Empty
    };

    partial void OnMetricChanged(DashboardMetricItem value)
    {
        OnPropertyChanged(nameof(Label));
        OnPropertyChanged(nameof(Value));
        OnPropertyChanged(nameof(Caption));
        OnPropertyChanged(nameof(Glyph));
        OnPropertyChanged(nameof(CacheStateText));
        OnPropertyChanged(nameof(AutomationName));
        OnPropertyChanged(nameof(TransitionId));
    }
}
