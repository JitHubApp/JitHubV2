namespace JitHub.Core.Services.Issues;

/// <summary>Limits for loading issue data from GitHub.</summary>
internal static class IssuePaging
{
    public const int PageSize = 100;
    public const int MaximumItemCount = 5000;
    public const int MaximumPageCount = MaximumItemCount / PageSize;
}
