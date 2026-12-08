using System.Windows.Input;

namespace JitHub.Core.ViewModels.Activities;

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class ActivityCardActionViewModel
{
    public string Label { get; set; } = string.Empty;

    public string Glyph { get; set; } = "\uE8A7";

    public ActivityNavigationTarget Target { get; set; } = new();

    public ICommand? Command { get; set; }
}
