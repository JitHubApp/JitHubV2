using System.Collections.ObjectModel;

namespace JitHub.Core.ViewModels.Stars;

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class StarNavigationGroup : ObservableCollection<StarNavigationItem>
{
    public StarNavigationGroup(string id, string title)
    {
        Id = id;
        Title = title;
    }

    public string Id { get; }
    public string Title { get; }
}
