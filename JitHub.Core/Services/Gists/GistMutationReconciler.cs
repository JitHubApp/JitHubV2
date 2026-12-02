using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub.Gists;
using JitHub.Core.Services.GitHub;

namespace JitHub.Core.Services.Gists;

/// <summary>
/// Removes saved changes once GitHub shows them, so the journal only holds
/// changes GitHub hasn't caught up with yet.
/// </summary>
internal sealed class GistMutationReconciler
{
    private readonly IGitHubQueryService _queryService;
    private readonly IGistMutationJournal _mutationJournal;

    public GistMutationReconciler(IGitHubQueryService queryService, IGistMutationJournal mutationJournal)
    {
        _queryService = queryService;
        _mutationJournal = mutationJournal;
    }

    /// <summary>
    /// Checks saved changes against GitHub's whole list. A delete is confirmed
    /// when the Gist is gone, and a new Gist when the list shows it as saved.
    /// Edits are only confirmed by <see cref="TryConfirmDetailAsync"/>.
    /// </summary>
    public async Task ReconcileLibraryAsync(
        string partition,
        IReadOnlyCollection<GitHubGist> authoritativeItems,
        IReadOnlyList<GistMutationJournalEntry> observedMutations,
        CancellationToken cancellationToken)
    {
        Dictionary<string, GitHubGist> authoritative = authoritativeItems
            .Where(static gist => !string.IsNullOrWhiteSpace(gist.Id))
            .ToDictionary(static gist => gist.Id, StringComparer.Ordinal);
        foreach (GistMutationJournalEntry mutation in observedMutations)
        {
            bool confirmed = mutation.Kind switch
            {
                GistMutationKind.Deleted => !authoritative.ContainsKey(mutation.GistId),
                GistMutationKind.Created when mutation.Gist is { } created =>
                    authoritative.TryGetValue(mutation.GistId, out GitHubGist? server) &&
                    HaveSameListDetails(server, created),
                _ => false
            };
            if (confirmed)
            {
                if (mutation.Kind == GistMutationKind.Deleted)
                {
                    await _queryService.InvalidateTagsAsync(
                        partition,
                        (string[])[GistCacheTagPolicy.Detail(partition, mutation.GistId)],
                        cancellationToken).ConfigureAwait(false);
                }

                await _mutationJournal.RemoveAsync(partition, mutation.GistId, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Removes a saved change when GitHub's copy of the Gist matches it.
    /// Returns whether it did.
    /// </summary>
    public async Task<bool> TryConfirmDetailAsync(
        string partition,
        string gistId,
        GitHubGist authoritative,
        GitHubGist pending,
        CancellationToken cancellationToken)
    {
        if (!HaveSameDetails(authoritative, pending))
        {
            return false;
        }

        await _mutationJournal.RemoveAsync(partition, gistId, cancellationToken).ConfigureAwait(false);
        return true;
    }

    private static bool HaveSameListDetails(GitHubGist authoritative, GitHubGist expected) =>
        string.Equals(authoritative.Description ?? string.Empty, expected.Description ?? string.Empty, StringComparison.Ordinal) &&
        authoritative.Public == expected.Public &&
        authoritative.Files.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase)
            .SetEquals(expected.Files.Keys);

    // File content is compared only when the saved copy has all of it.
    private static bool HaveSameDetails(GitHubGist authoritative, GitHubGist expected)
    {
        if (!HaveSameListDetails(authoritative, expected))
        {
            return false;
        }

        foreach ((string filename, GitHubGistFile expectedFile) in expected.Files)
        {
            if (!authoritative.Files.TryGetValue(filename, out GitHubGistFile? actualFile))
            {
                return false;
            }

            if (!expectedFile.Truncated && expectedFile.Content is { } expectedContent &&
                !string.Equals(actualFile.Content, expectedContent, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }
}
