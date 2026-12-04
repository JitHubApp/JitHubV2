using JitHub.Core.Services.Stars;

namespace JitHub.Core.ViewModels.Stars;

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class StarSortOption
{
    public StarSortOption(StarLibrarySort value, string label)
    {
        Value = value;
        Label = label;
    }

    public StarLibrarySort Value { get; }
    public string Label { get; }
    public override string ToString() => Label;
}
