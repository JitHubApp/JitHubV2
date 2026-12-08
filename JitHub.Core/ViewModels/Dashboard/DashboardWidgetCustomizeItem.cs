using System;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;

namespace JitHub.Core.ViewModels.Dashboard;

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class DashboardWidgetCustomizeItem : ObservableObject
{
    private bool _isVisible = true;
    private string _rail = "main";

    public string Id { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string Glyph { get; set; } = "\uE8A7";

    public bool IsVisible
    {
        get => _isVisible;
        set => SetProperty(ref _isVisible, value);
    }

    public string Rail
    {
        get => _rail;
        set
        {
            if (SetProperty(ref _rail, string.IsNullOrWhiteSpace(value) ? "main" : value))
            {
                OnPropertyChanged(nameof(RailLabel));
                OnPropertyChanged(nameof(ToggleRailLabel));
            }
        }
    }

    public string RailLabel => string.Equals(Rail, "side", StringComparison.Ordinal)
        ? "Side rail"
        : "Main rail";

    public string ToggleRailLabel => string.Equals(Rail, "side", StringComparison.Ordinal)
        ? "Move to main"
        : "Move to side";

    public ICommand? ToggleVisibilityCommand { get; set; }

    public ICommand? MoveUpCommand { get; set; }

    public ICommand? MoveDownCommand { get; set; }

    public ICommand? ToggleRailCommand { get; set; }

    public string AutomationId => $"DashboardCustomize_{Id}";

    public string VisibilityAutomationId => $"{AutomationId}_Visibility";

    public string MoveUpAutomationId => $"{AutomationId}_MoveUp";

    public string MoveDownAutomationId => $"{AutomationId}_MoveDown";

    public string ToggleRailAutomationId => $"{AutomationId}_ToggleRail";

    public string VisibilityAutomationName => $"Show {Title}";

    public string MoveUpAutomationName => $"Move {Title} up";

    public string MoveDownAutomationName => $"Move {Title} down";
}
