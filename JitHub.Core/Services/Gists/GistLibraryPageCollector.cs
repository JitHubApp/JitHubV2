using System;
using System.Collections.Generic;
using System.Linq;
using JitHub.Core.Models.GitHub.Gists;

namespace JitHub.Core.Services.Gists;

/// <summary>
/// Collects the pages GitHub returns for each account, from the first page to
/// the last, so saved changes can be checked against the whole list.
/// </summary>
internal sealed class GistLibraryPageCollector
{
    private readonly object _gate = new();
    private readonly Dictionary<string, Collection> _collections = new(StringComparer.Ordinal);

    /// <summary>
    /// Adds a page GitHub returned. Returns the whole list after its last page,
    /// or null until then. The first page starts over. A page out of order, or
    /// with another page size, drops what was collected.
    /// </summary>
    public GitHubGist[]? AddPage(
        string partition,
        int page,
        int pageSize,
        IReadOnlyCollection<GitHubGist> authoritativeItems)
    {
        lock (_gate)
        {
            if (page == 1)
            {
                _collections[partition] = new Collection(pageSize);
            }

            if (!_collections.TryGetValue(partition, out Collection? collection) ||
                collection.PageSize != pageSize ||
                collection.NextPage != page)
            {
                _collections.Remove(partition);
                return null;
            }

            foreach (GitHubGist gist in authoritativeItems)
            {
                if (!string.IsNullOrWhiteSpace(gist.Id))
                {
                    collection.Items[gist.Id] = gist;
                }
            }

            collection.NextPage++;
            if (authoritativeItems.Count >= pageSize)
            {
                return null;
            }

            _collections.Remove(partition);
            return collection.Items.Values.ToArray();
        }
    }

    private sealed class Collection(int pageSize)
    {
        public int PageSize { get; } = pageSize;

        public int NextPage { get; set; } = 1;

        public Dictionary<string, GitHubGist> Items { get; } = new(StringComparer.Ordinal);
    }
}
