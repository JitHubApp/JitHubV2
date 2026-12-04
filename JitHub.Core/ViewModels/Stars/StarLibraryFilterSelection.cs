using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using JitHub.Core.Services.Stars;

namespace JitHub.Core.ViewModels.Stars;

/// <summary>The filter labels chosen on the Stars page at one moment.</summary>
internal sealed record StarLibraryFilterSelection(
    string? Language,
    string? Owner,
    string? Topic,
    string? Visibility,
    string? Kind,
    string? Activity,
    string? CategoryState)
{
    /// <summary>
    /// Turns the labels into a library filter. A blank yes/no choice counts as
    /// its first specific option, as it always has on this page.
    /// </summary>
    public StarLibraryFilter ToFilter() => new(
        IsDefault(Language, StarLibraryText.AllLanguages) ? [] : [Language],
        IsDefault(Owner, StarLibraryText.AllOwners) ? [] : [Owner],
        IsDefault(Topic, StarLibraryText.AllTopics) ? [] : [Topic],
        IsDefault(Visibility, StarLibraryText.Public) ? false : IsDefault(Visibility, StarLibraryText.Private) ? true : null,
        IsDefault(Kind, StarLibraryText.Sources) ? false : IsDefault(Kind, StarLibraryText.Forks) ? true : null,
        IsDefault(Activity, StarLibraryText.Active) ? false : IsDefault(Activity, StarLibraryText.Archived) ? true : null,
        IsDefault(CategoryState, StarLibraryText.Categorized) ? true : IsDefault(CategoryState, StarLibraryText.Uncategorized) ? false : null);

    /// <summary>The filters that differ from their defaults, in chip order, keyed by filter id.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> GetActiveFilters()
    {
        List<KeyValuePair<string, string>> active = [];
        AddIfActive("language", Language, StarLibraryText.AllLanguages);
        AddIfActive("owner", Owner, StarLibraryText.AllOwners);
        AddIfActive("topic", Topic, StarLibraryText.AllTopics);
        AddIfActive("visibility", Visibility, StarLibraryText.AllVisibility);
        AddIfActive("kind", Kind, StarLibraryText.AllRepositories);
        AddIfActive("activity", Activity, StarLibraryText.ActiveAndArchived);
        AddIfActive("category", CategoryState, StarLibraryText.AnyCategory);
        return active;

        void AddIfActive(string id, string? value, string defaultValue)
        {
            if (!IsDefault(value, defaultValue))
            {
                active.Add(new KeyValuePair<string, string>(id, value));
            }
        }
    }

    private static bool IsDefault([NotNullWhen(false)] string? value, string defaultValue) =>
        StarLibraryFilterOptions.IsDefault(value, defaultValue);
}
