using System.Collections.Generic;

namespace JitHub.Core.ViewModels.Activities;

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class ActivityCardViewModel
{
    public string EventId { get; set; } = string.Empty;

    public string EventType { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string Subtitle { get; set; } = string.Empty;

    public string? ActorLogin { get; set; }

    public string? ActorAvatarUrl { get; set; }

    public string RepoDisplayName { get; set; } = string.Empty;

    public string TimestampText { get; set; } = string.Empty;

    public string Glyph { get; set; } = "\uE8A7";

    public ActivityCardTone Tone { get; set; }

    public List<ActivitySentencePartViewModel> SentenceParts { get; set; } = [];

    public List<ActivityCardDetailViewModel> Details { get; set; } = [];

    public List<ActivityCardActionViewModel> Actions { get; set; } = [];

    public List<ActivityNavigationTarget> UnsupportedTodos { get; set; } = [];

    public bool HasDetails => Details.Count > 0;

    public bool HasActions => Actions.Count > 0;
}
