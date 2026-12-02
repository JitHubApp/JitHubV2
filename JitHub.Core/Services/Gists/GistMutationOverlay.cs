using System;
using System.Collections.Generic;
using System.Linq;
using JitHub.Core.Models.GitHub.Gists;

namespace JitHub.Core.Services.Gists;

/// <summary>Shows saved changes on top of a list of Gists from GitHub or the cache.</summary>
internal static class GistMutationOverlay
{
    /// <summary>
    /// Applies changes in the order they were made. Edits replace Gists in
    /// place and deletes remove them. New Gists are added at the top only when
    /// <paramref name="includeCreates"/> is true, such as for the first page.
    /// </summary>
    public static GitHubGist[] Apply(
        IEnumerable<GitHubGist> source,
        IReadOnlyList<GistMutationJournalEntry> mutations,
        bool includeCreates)
    {
        List<GitHubGist> items = source
            .Where(static gist => !string.IsNullOrWhiteSpace(gist.Id))
            .ToList();
        foreach (GistMutationJournalEntry mutation in mutations.OrderBy(static entry => entry.RecordedAt))
        {
            int index = items.FindIndex(gist => string.Equals(gist.Id, mutation.GistId, StringComparison.Ordinal));
            if (mutation.Kind == GistMutationKind.Deleted)
            {
                if (index >= 0)
                {
                    items.RemoveAt(index);
                }

                continue;
            }

            if (mutation.Gist is not { } gist)
            {
                continue;
            }

            if (index >= 0)
            {
                items[index] = gist;
            }
            else if (includeCreates && mutation.Kind == GistMutationKind.Created)
            {
                items.Insert(0, gist);
            }
        }

        return items.ToArray();
    }
}
