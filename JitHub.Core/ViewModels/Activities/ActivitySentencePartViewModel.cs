using System.Windows.Input;

namespace JitHub.Core.ViewModels.Activities;

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class ActivitySentencePartViewModel
{
    public string Text { get; set; } = string.Empty;

    public string Glyph { get; set; } = string.Empty;

    public ActivityNavigationTarget? Target { get; set; }

    public ICommand? Command { get; set; }

    public bool IsEmphasized { get; set; }

    public bool IsAction => Target is not null
        && Target.Kind != ActivityNavigationTargetKind.UnsupportedTodo
        && Command is not null;
}
