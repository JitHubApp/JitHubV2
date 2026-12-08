using System;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using JitHub.Core.Models.GitHub.Gists;
using JitHub.Core.Services.Gists;

namespace JitHub.Core.ViewModels.Gists;

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class GistViewItem : ObservableObject
{
    public GitHubGist Gist { get; private set; } = new();

    public string StableKey => Gist.Id;

    public string AutomationId => $"GistRow_{(string.IsNullOrWhiteSpace(StableKey) ? "unknown" : StableKey)}";

    public string Title => GistLibraryProjection.GetTitle(Gist);

    public string FileSummary => GistLibraryProjection.GetFileSummary(Gist);

    public string VisibilityText => Gist.Public ? "Public" : "Secret";

    public string UpdatedText => FormatRelativeTime(Gist.UpdatedAt);

    public string AutomationName => $"{Title}, {VisibilityText}, {FileSummary}, {UpdatedText}";

    public bool ApplyGist(GitHubGist gist)
    {
        bool changed = !GistLibraryProjection.HasSameListProjection(Gist, gist);
        Gist = gist;
        if (changed)
        {
            OnPropertyChanged(nameof(Gist));
            OnPropertyChanged(nameof(StableKey));
            OnPropertyChanged(nameof(AutomationId));
            OnPropertyChanged(nameof(Title));
            OnPropertyChanged(nameof(FileSummary));
            OnPropertyChanged(nameof(VisibilityText));
            OnPropertyChanged(nameof(UpdatedText));
            OnPropertyChanged(nameof(AutomationName));
        }

        return changed;
    }

    public static GistViewItem Create(GitHubGist gist)
    {
        GistViewItem item = new();
        item.ApplyGist(gist);
        return item;
    }

    private static string FormatRelativeTime(DateTimeOffset value)
    {
        TimeSpan age = DateTimeOffset.Now - value.ToLocalTime();
        if (age.TotalMinutes < 1)
        {
            return "Updated just now";
        }

        if (age.TotalHours < 1)
        {
            return $"Updated {(int)Math.Max(1, age.TotalMinutes)}m ago";
        }

        if (age.TotalDays < 1)
        {
            return $"Updated {(int)Math.Max(1, age.TotalHours)}h ago";
        }

        return age.TotalDays < 30
            ? $"Updated {(int)Math.Max(1, age.TotalDays)}d ago"
            : value.ToLocalTime().ToString("MMM d, yyyy", CultureInfo.CurrentCulture);
    }
}
