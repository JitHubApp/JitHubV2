using System;
using System.Collections.Generic;

namespace JitHub.Core.Services.PullRequests;

/// <summary>
/// Collects the items of a section page by page. It leaves out items it
/// already has and stops at the section's limit.
/// </summary>
internal sealed class PullRequestSectionItems<T>
    where T : class
{
    private readonly List<T> _items = [];
    private readonly HashSet<string> _keys = new(StringComparer.Ordinal);
    private readonly Func<T, string> _keySelector;
    private readonly int _limit;

    /// <param name="keySelector">Tells items apart. Items with a blank key are always kept.</param>
    /// <param name="apiLimit">The most items to keep, or null for no limit.</param>
    public PullRequestSectionItems(Func<T, string> keySelector, int? apiLimit)
    {
        _keySelector = keySelector;
        _limit = apiLimit ?? int.MaxValue;
    }

    public IReadOnlyCollection<T> Items => _items;

    /// <summary>True once the section has reached its limit.</summary>
    public bool IsApiLimited { get; private set; }

    /// <summary>Adds a page's new items.</summary>
    /// <returns>True if the page added any items.</returns>
    public bool AddPage(T[] pageItems)
    {
        int previousItemCount = _items.Count;
        foreach (T item in pageItems)
        {
            string key = _keySelector(item);
            // GitHub IDs are authoritative when present. Preserve identityless rows in
            // page order so the presentation layer can assign an owner/ordinal identity.
            if (string.IsNullOrWhiteSpace(key) || _keys.Add(key))
            {
                _items.Add(item);
            }
        }

        IsApiLimited = _items.Count >= _limit;
        if (IsApiLimited && _items.Count > _limit)
        {
            _items.RemoveRange(_limit, _items.Count - _limit);
        }

        return _items.Count != previousItemCount;
    }
}
