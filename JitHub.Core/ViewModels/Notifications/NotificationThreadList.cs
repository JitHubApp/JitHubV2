using System;
using System.Collections.Generic;
using System.Linq;
using JitHub.Core.Models.GitHub.Notifications;
using JitHub.Core.Services.Me;

namespace JitHub.Core.ViewModels.Notifications;

/// <summary>
/// The notification threads the page has loaded for the selected filter, in
/// order, and whether they are the whole list.
/// </summary>
internal sealed class NotificationThreadList
{
    private readonly List<GitHubNotificationThread> _threads = [];

    public int Count => _threads.Count;

    public IReadOnlyList<GitHubNotificationThread> Threads => _threads;

    public PagedDataCompleteness Completeness { get; set; } = PagedDataCompleteness.Loading;

    public bool HasUnread => _threads.Any(static thread => thread.Unread);

    /// <summary>
    /// Adds a page of threads. A thread that is already loaded is replaced where it
    /// is; a new thread goes at the end.
    /// </summary>
    public void AddPage(IEnumerable<GitHubNotificationThread> page)
    {
        HashSet<string> existing = _threads.Select(static thread => thread.Id).ToHashSet(StringComparer.Ordinal);
        foreach (GitHubNotificationThread thread in page)
        {
            int index = _threads.FindIndex(existingThread => string.Equals(existingThread.Id, thread.Id, StringComparison.Ordinal));
            if (index >= 0)
            {
                _threads[index] = thread;
            }
            else if (existing.Add(thread.Id))
            {
                _threads.Add(thread);
            }
        }
    }

    /// <summary>
    /// Puts a fresh first page at the top, followed by the loaded threads it does
    /// not contain.
    /// </summary>
    public void ReplaceFirstPage(IReadOnlyCollection<GitHubNotificationThread> firstPage)
    {
        HashSet<string> firstPageIds = firstPage.Select(static thread => thread.Id).ToHashSet(StringComparer.Ordinal);
        List<GitHubNotificationThread> merged = [.. firstPage];
        merged.AddRange(_threads.Where(thread => !firstPageIds.Contains(thread.Id)));
        _threads.Clear();
        _threads.AddRange(merged);
    }

    public void Remove(string id) =>
        _threads.RemoveAll(thread => string.Equals(thread.Id, id, StringComparison.Ordinal));

    public void Clear() => _threads.Clear();

    /// <summary>
    /// The threads whose title, repository, type or reason contains the search
    /// text, or every thread when the search is blank.
    /// </summary>
    public IEnumerable<GitHubNotificationThread> Matching(string searchText)
    {
        string search = searchText.Trim();
        if (string.IsNullOrWhiteSpace(search))
        {
            return _threads;
        }

        return _threads.Where(thread =>
            thread.Subject.Title.Contains(search, StringComparison.OrdinalIgnoreCase)
            || thread.Repository.FullName.Contains(search, StringComparison.OrdinalIgnoreCase)
            || thread.Subject.Type.Contains(search, StringComparison.OrdinalIgnoreCase)
            || thread.Reason.Contains(search, StringComparison.OrdinalIgnoreCase));
    }
}
