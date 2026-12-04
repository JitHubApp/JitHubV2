using System.Windows.Input;
using JitHub.Core.Services.Localization;

namespace JitHub.Core.ViewModels.Stars;

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class StarFilterChipViewItem
{
    public StarFilterChipViewItem(string id, string label, ICommand removeCommand)
    {
        Id = id;
        Label = label;
        RemoveCommand = removeCommand;
    }

    public string Id { get; }
    public string Label { get; }
    public ICommand RemoveCommand { get; }
    public string AutomationId => "StarsFilterChip_" + Id;
    public string AutomationName => LocalizedResourceText.Format(
        "Stars/Filters/RemoveAutomationNameFormat",
        "Remove filter {0}",
        Label);
}
