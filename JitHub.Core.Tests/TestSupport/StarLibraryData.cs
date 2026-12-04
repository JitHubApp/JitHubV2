using System.Globalization;
using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.Services.Stars;

namespace JitHub.Core.Tests.TestSupport;

/// <summary>Builds star library data for tests and describes queries in one line.</summary>
internal static class StarLibraryData
{
    public static readonly DateTimeOffset Created = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

    public static GitHubRepository Repository(long id, string owner = "octo", string? name = null) => new()
    {
        Id = id,
        Name = name ?? $"repo{id}",
        FullName = $"{owner}/{name ?? $"repo{id}"}",
        HtmlUrl = $"https://github.com/{owner}/{name ?? $"repo{id}"}",
        Owner = new GitHubRepositoryOwner { Login = owner }
    };

    public static StarLibraryItem Item(long id, params StarCategory[] categories) =>
        new(Repository(id), Created, categories);

    public static StarLibraryItem[] Items(params long[] ids) => ids.Select(static id => Item(id)).ToArray();

    public static StarCategory Category(string id, string name, int position = 0, int count = 0, string color = "#112233") =>
        new(id, "42", name, color, position, count, Created, Created);

    public static StarSyncState Sync(bool complete = true, bool syncing = false, string error = "") =>
        new("42", null, null, complete, syncing, 0, error);

    public static StarLibraryPage Page(
        IReadOnlyList<StarLibraryItem>? items = null,
        int? total = null,
        bool hasMore = false,
        StarSyncState? sync = null)
    {
        items ??= [];
        return new StarLibraryPage(items, total ?? items.Count, hasMore, sync ?? Sync());
    }

    public static StarLibrarySnapshot Snapshot(
        StarLibraryPage? page = null,
        IReadOnlyList<StarCategory>? categories = null,
        IReadOnlyList<string>? languages = null,
        IReadOnlyList<string>? owners = null,
        IReadOnlyList<string>? topics = null,
        IReadOnlyDictionary<StarSmartList, int>? counts = null) =>
        new(
            page ?? Page(),
            categories ?? [],
            languages ?? [],
            owners ?? [],
            topics ?? [],
            counts ?? new Dictionary<StarSmartList, int>());

    /// <summary>Describes a query as "user smartList category search filter sort offset+limit".</summary>
    public static string Describe(StarLibraryQuery query) =>
        string.Join(
            ' ',
            query.UserId,
            query.SmartList.ToString(),
            "category=" + (query.CategoryId ?? "-"),
            $"search='{query.SearchText}'",
            Describe(query.Filter),
            "sort=" + query.Sort,
            $"{query.Offset.ToString(CultureInfo.InvariantCulture)}+{query.Limit.ToString(CultureInfo.InvariantCulture)}");

    /// <summary>Describes a filter, or "no-filter" when it is empty.</summary>
    public static string Describe(StarLibraryFilter filter)
    {
        List<string> parts = [];
        AddValues(parts, "languages", filter.Languages);
        AddValues(parts, "owners", filter.Owners);
        AddValues(parts, "topics", filter.Topics);
        AddFlag(parts, "private", filter.IsPrivate);
        AddFlag(parts, "fork", filter.IsFork);
        AddFlag(parts, "archived", filter.IsArchived);
        AddFlag(parts, "categorized", filter.IsCategorized);
        return parts.Count == 0 ? "no-filter" : string.Join(',', parts);
    }

    private static void AddValues(List<string> parts, string name, string[] values)
    {
        if (values.Length > 0)
        {
            parts.Add($"{name}=[{string.Join('|', values)}]");
        }
    }

    private static void AddFlag(List<string> parts, string name, bool? value)
    {
        if (value is bool flag)
        {
            parts.Add($"{name}={(flag ? "yes" : "no")}");
        }
    }
}
