using CommunityToolkit.Mvvm.ComponentModel;

namespace JitHub.Core.ViewModels.Gists;

public sealed partial class GistEditorFileDraft : ObservableObject
{
    public string OriginalFilename { get; init; } = string.Empty;

    public bool IsContentAvailable { get; init; } = true;

    [ObservableProperty]
    public partial string Filename { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Content { get; set; } = string.Empty;

    public string AutomationName => string.IsNullOrWhiteSpace(Filename)
        ? "Untitled Gist file"
        : $"Gist file {Filename.Trim()}";

    partial void OnFilenameChanged(string value)
    {
        OnPropertyChanged(nameof(AutomationName));
    }
}
