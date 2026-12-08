using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.ViewModels.Repositories;

namespace JitHub.Core.ViewModels.Dashboard;

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class DashboardRepositoryCardItem : ObservableObject
{
    [ObservableProperty]
    public partial GitHubRepository Repository { get; set; } = new();

    public string FullName => Repository.FullName;

    public string Name => Repository.Name;

    public string Owner => Repository.Owner.Login;

    public string OwnerAvatarUrl => Repository.Owner.AvatarUrl ?? string.Empty;

    public string Description => string.IsNullOrWhiteSpace(Repository.Description)
        ? "No description provided."
        : Repository.Description!;

    public string Language => string.IsNullOrWhiteSpace(Repository.Language) ? "Unknown" : Repository.Language!;

    public string LanguageColor => RepositoryLanguageColorPalette.GetHex(Language);

    public string StarsText => RepositoryDisplayFormatter.FormatCount(Repository.StargazersCount);

    public string ForksText => RepositoryDisplayFormatter.FormatCount(Repository.ForksCount);

    public string UpdatedText => RepositoryDisplayFormatter.FormatRelativeUpdate(Repository.UpdatedAt);

    public string VisibilityText => Repository.Private ? "Private" : "Public";

    public string AutomationId => $"DashboardRepository_{Repository.Id}";

    public string AutomationName => $"Open repository {FullName}";

    public string Glyph => Repository.Private ? "\uE72E" : "\uE8B7";

    public ICommand? Command { get; set; }

    partial void OnRepositoryChanged(GitHubRepository value)
    {
        OnPropertyChanged(nameof(FullName));
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(Owner));
        OnPropertyChanged(nameof(OwnerAvatarUrl));
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(Language));
        OnPropertyChanged(nameof(LanguageColor));
        OnPropertyChanged(nameof(StarsText));
        OnPropertyChanged(nameof(ForksText));
        OnPropertyChanged(nameof(UpdatedText));
        OnPropertyChanged(nameof(VisibilityText));
        OnPropertyChanged(nameof(AutomationId));
        OnPropertyChanged(nameof(AutomationName));
        OnPropertyChanged(nameof(Glyph));
    }
}
