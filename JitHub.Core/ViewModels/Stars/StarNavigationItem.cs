using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using JitHub.Core.Services.Stars;

namespace JitHub.Core.ViewModels.Stars;

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class StarNavigationItem : ObservableObject
{
    public StarNavigationItem(
        string id,
        string title,
        string glyph,
        int count,
        StarSmartList smartList,
        StarCategoryViewItem? category)
    {
        Id = id;
        Title = title;
        Glyph = glyph;
        Count = count;
        SmartList = smartList;
        Category = category;
    }

    public string Id { get; }
    public string Title { get; }
    public string Glyph { get; }
    public int Count { get; }
    public string CountText => Count.ToString("N0", CultureInfo.CurrentCulture);
    public StarSmartList SmartList { get; }
    public StarCategoryViewItem? Category { get; }
    public bool IsCustomCategory => Category is not null;
    [ObservableProperty]
    public partial bool IsDropTarget { get; set; }
    public string AccentColor => Category?.AccentColor ?? string.Empty;
    public string AutomationId => "StarsNavigation_" + Id.Replace(':', '_');
}
