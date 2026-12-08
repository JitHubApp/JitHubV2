using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;

namespace JitHub.Core.ViewModels.Dashboard;

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class DashboardNotificationItem : ObservableObject
{
    public string Id { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Title { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Subtitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string MetaText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Glyph { get; set; } = "\uE8BD";

    [ObservableProperty]
    public partial bool IsUnread { get; set; }

    public ICommand? Command { get; set; }

    public string AutomationId => $"DashboardNotification_{Id}";

    public string AutomationName => $"Open notification {Title}";
}
