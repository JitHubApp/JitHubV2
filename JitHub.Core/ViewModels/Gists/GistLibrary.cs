using System;
using System.Collections.Generic;
using System.Linq;
using JitHub.Core.Models.GitHub.Gists;
using JitHub.Core.Services.Gists;

namespace JitHub.Core.ViewModels.Gists;

/// <summary>
/// Every gist the Gists page knows for the current account, by id, whether or not the
/// filters show it. It is read and written from background threads, so it holds its own lock.
/// </summary>
internal sealed class GistLibrary
{
    private readonly Dictionary<string, GitHubGist> _gists = new(StringComparer.Ordinal);
    private readonly object _gate = new();

    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _gists.Count;
            }
        }
    }

    /// <summary>Adds or replaces a page of gists. Gists without an id are skipped.</summary>
    public void Merge(IEnumerable<GitHubGist> gists)
    {
        lock (_gate)
        {
            foreach (GitHubGist gist in gists)
            {
                if (!string.IsNullOrWhiteSpace(gist.Id))
                {
                    KeepLoadedFileContent(gist);
                    _gists[gist.Id] = gist;
                }
            }
        }
    }

    /// <summary>Adds or replaces one gist, keeping file content already loaded for it.</summary>
    public void Upsert(GitHubGist gist)
    {
        lock (_gate)
        {
            KeepLoadedFileContent(gist);
            _gists[gist.Id] = gist;
        }
    }

    public void Remove(string gistId)
    {
        lock (_gate)
        {
            _gists.Remove(gistId);
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _gists.Clear();
        }
    }

    /// <summary>Removes every gist GitHub no longer lists.</summary>
    /// <returns>True when <paramref name="selectedId"/> was one of them.</returns>
    public bool RemoveMissing(IReadOnlySet<string> authoritativeIds, string? selectedId)
    {
        lock (_gate)
        {
            foreach (string missingId in _gists.Keys
                .Where(id => !authoritativeIds.Contains(id))
                .ToArray())
            {
                _gists.Remove(missingId);
            }

            return selectedId is not null && !_gists.ContainsKey(selectedId);
        }
    }

    /// <summary>The gists the search and filter show, in the sort order.</summary>
    public GistLibraryProjectionSnapshot CreateSnapshot(
        string search,
        GistVisibilityFilter filter,
        GistLibrarySort sort)
    {
        lock (_gate)
        {
            return GistLibraryProjection.CreateSnapshot(_gists.Values, search, filter, sort);
        }
    }

    /// <summary>Records the full content of a file that GitHub had truncated.</summary>
    public void ApplyFullFileContent(string gistId, string filename, string content)
    {
        lock (_gate)
        {
            if (_gists.TryGetValue(gistId, out GitHubGist? gist) &&
                gist.Files.TryGetValue(filename, out GitHubGistFile? file))
            {
                file.Content = content;
                file.Truncated = false;
            }
        }
    }

    /// <summary>
    /// Carries file content this library already has into <paramref name="incoming"/> when
    /// GitHub sent the gist without it, as list pages do. Callers hold the lock.
    /// </summary>
    private void KeepLoadedFileContent(GitHubGist incoming)
    {
        if (!_gists.TryGetValue(incoming.Id, out GitHubGist? existing))
        {
            return;
        }

        foreach ((string filename, GitHubGistFile incomingFile) in incoming.Files)
        {
            if (!existing.Files.TryGetValue(filename, out GitHubGistFile? existingFile))
            {
                continue;
            }

            if (string.IsNullOrEmpty(incomingFile.Content) && !string.IsNullOrEmpty(existingFile.Content))
            {
                incomingFile.Content = existingFile.Content;
            }

            incomingFile.RawUrl ??= existingFile.RawUrl;

            if (!existingFile.Truncated && !string.IsNullOrEmpty(existingFile.Content))
            {
                incomingFile.Truncated = false;
            }
        }
    }
}
