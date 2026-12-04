using JitHub.Core.Services.Stars;

namespace JitHub.Core.ViewModels.Stars;

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class StarCategoryViewItem
{
    public StarCategoryViewItem(StarCategory category)
    {
        Category = category;
    }

    public StarCategory Category { get; }
    public string Id => Category.Id;
    public string Name => Category.Name;
    public string Color => Category.Color;
    public int Position => Category.Position;
    public int Count => Category.RepositoryCount;
    public string AccentColor => Color;
}
