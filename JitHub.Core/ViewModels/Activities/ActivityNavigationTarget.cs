using JitHub.Core.Models.GitHub.Repositories;

namespace JitHub.Core.ViewModels.Activities;

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class ActivityNavigationTarget
{
    public ActivityNavigationTargetKind Kind { get; set; }

    public string Label { get; set; } = string.Empty;

    public string RepositoryFullName { get; set; } = string.Empty;

    public string? Branch { get; set; }

    public int Number { get; set; }

    public string? Sha { get; set; }

    public string? UnsupportedReason { get; set; }

    public GitHubRepository? Repository { get; set; }
}
