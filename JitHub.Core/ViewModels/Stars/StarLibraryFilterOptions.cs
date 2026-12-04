using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

namespace JitHub.Core.ViewModels.Stars;

/// <summary>Rules for the Stars page's filter choices and their saved values.</summary>
internal static class StarLibraryFilterOptions
{
    /// <summary>A blank value counts as the default choice.</summary>
    public static bool IsDefault([NotNullWhen(false)] string? value, string defaultValue) =>
        string.IsNullOrWhiteSpace(value) || string.Equals(value, defaultValue, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Maps a saved value to the current language's default when it is blank or the
    /// English default an older version saved.
    /// </summary>
    public static string NormalizeSessionDefault(string? value, string englishDefault, string localizedDefault) =>
        string.IsNullOrWhiteSpace(value) ||
        string.Equals(value, englishDefault, StringComparison.OrdinalIgnoreCase)
            ? localizedDefault
            : value;

    /// <summary>
    /// Maps a saved value to the matching option in the current language, accepting
    /// either the localized or the English label. Anything else becomes the first option.
    /// </summary>
    public static string NormalizeOption(
        string? value,
        IReadOnlyList<string> localizedOptions,
        IReadOnlyList<string> englishOptions)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return localizedOptions[0];
        }

        for (int index = 0; index < localizedOptions.Count && index < englishOptions.Count; index++)
        {
            if (string.Equals(value, localizedOptions[index], StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, englishOptions[index], StringComparison.OrdinalIgnoreCase))
            {
                return localizedOptions[index];
            }
        }

        return localizedOptions[0];
    }

    /// <summary>
    /// Replaces the options with the "all" label and the distinct non-blank values,
    /// then returns the option that keeps the selection, or the "all" label.
    /// </summary>
    public static string ReplaceOptions(
        ObservableCollection<string> target,
        string allLabel,
        IEnumerable<string> values,
        string? selectedValue)
    {
        string selection = string.IsNullOrWhiteSpace(selectedValue) ? allLabel : selectedValue;
        target.Clear();
        target.Add(allLabel);
        foreach (string value in values.Where(static value => !string.IsNullOrWhiteSpace(value)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            target.Add(value);
        }

        return target.FirstOrDefault(value => string.Equals(value, selection, StringComparison.OrdinalIgnoreCase))
            ?? allLabel;
    }
}
