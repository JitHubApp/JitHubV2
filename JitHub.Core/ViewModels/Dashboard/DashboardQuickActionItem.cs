using System.Windows.Input;
using JitHub.Core.ViewModels.Activities;

namespace JitHub.Core.ViewModels.Dashboard;

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class DashboardQuickActionItem
{
    public string Id { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string Subtitle { get; set; } = string.Empty;

    public string Glyph { get; set; } = "\uE8A7";

    public ActivityCardTone Tone { get; set; } = ActivityCardTone.Accent;

    public ICommand? Command { get; set; }

    public string AutomationId => $"DashboardQuickAction_{Id}";

    public string AutomationName => Title;
}
