using System;
using CommunityToolkit.Mvvm.ComponentModel;
using JitHub.Core.Models.GitHub.Gists;
using JitHub.Core.Services.Gists;

namespace JitHub.Core.ViewModels.Gists;

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class GistFileViewItem : ObservableObject
{
    private GistFileRenderModel _renderModel = GistFileRenderPolicy.Create(string.Empty);

    public GitHubGistFile File { get; private set; } = new();

    public string StableKey => File.Filename;

    public string Filename => string.IsNullOrWhiteSpace(File.Filename) ? "file" : File.Filename;

    public string LanguageText => string.IsNullOrWhiteSpace(File.Language) ? "Text" : File.Language;

    public string SizeText => File.Size < 1024
        ? $"{File.Size} B"
        : $"{File.Size / 1024d:0.#} KB";

    public string ContentText => _renderModel.PreviewText;

    public bool IsPreviewCapped => _renderModel.IsCapped;

    public string PreviewStatus => _renderModel.StatusText;

    public bool IsTruncated => File.Truncated;

    public string TruncationText => GistFileContentPolicy.GetTruncationMessage(File);

    public string AutomationName => $"{Filename}, {LanguageText}, {SizeText}";

    public bool ApplyFile(GitHubGistFile file)
    {
        bool changed = !string.Equals(File.Filename, file.Filename, StringComparison.Ordinal)
            || !string.Equals(File.Content, file.Content, StringComparison.Ordinal)
            || !string.Equals(File.Language, file.Language, StringComparison.Ordinal)
            || File.Size != file.Size
            || File.Truncated != file.Truncated;
        File = file;
        _renderModel = GistFileRenderPolicy.Create(GistFileContentPolicy.GetPreviewText(file));
        if (changed)
        {
            OnPropertyChanged(nameof(File));
            OnPropertyChanged(nameof(StableKey));
            OnPropertyChanged(nameof(Filename));
            OnPropertyChanged(nameof(LanguageText));
            OnPropertyChanged(nameof(SizeText));
            OnPropertyChanged(nameof(ContentText));
            OnPropertyChanged(nameof(IsPreviewCapped));
            OnPropertyChanged(nameof(PreviewStatus));
            OnPropertyChanged(nameof(IsTruncated));
            OnPropertyChanged(nameof(TruncationText));
            OnPropertyChanged(nameof(AutomationName));
        }

        return changed;
    }

    public void ApplyFullContent(string content)
    {
        File.Content = content;
        File.Truncated = false;
        _renderModel = GistFileRenderPolicy.Create(content);
        OnPropertyChanged(nameof(File));
        OnPropertyChanged(nameof(ContentText));
        OnPropertyChanged(nameof(IsPreviewCapped));
        OnPropertyChanged(nameof(PreviewStatus));
        OnPropertyChanged(nameof(IsTruncated));
        OnPropertyChanged(nameof(TruncationText));
        OnPropertyChanged(nameof(AutomationName));
    }

    public static GistFileViewItem Create(GitHubGistFile file)
    {
        GistFileViewItem item = new();
        item.ApplyFile(file);
        return item;
    }
}
