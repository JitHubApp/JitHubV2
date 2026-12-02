using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using JitHub.Core.Models.GitHub.Gists;
using JitHub.Core.Services.Performance;

namespace JitHub.Core.Services.Gists;

/// <summary>
/// The demo Gist list shown when no one is signed in. Keeps demo creates,
/// edits and deletes in memory, so they last as long as this instance.
/// </summary>
internal sealed class GistPreviewLibrary
{
    private const int DefaultItemCount = 137;
    private readonly object _gate = new();
    private readonly Dictionary<string, GitHubGist> _overrides = new(StringComparer.Ordinal);
    private readonly HashSet<string> _deletedIds = new(StringComparer.Ordinal);
    private int _createSequence;

    /// <summary>
    /// New demo Gists and the numbered templates, newest first, without
    /// deleted ones. The performance fixture sets how many templates there are.
    /// </summary>
    public GitHubGist[] GetPage(int page, int pageSize)
    {
        int total = ProductPerformanceLargeAccountFixture.IsBenchmarkEnabled
            ? ProductPerformanceLargeAccountFixture.BenchmarkItemCount(ProductPerformanceLargeAccountFixture.GistCount)
            : DefaultItemCount;
        GitHubGist[] snapshot;
        lock (_gate)
        {
            snapshot = _overrides.Values
                .Where(gist => gist.Id.StartsWith("preview-created-", StringComparison.Ordinal))
                .Concat(Enumerable.Range(1, total).Select(GistPreviewData.CreateTemplate))
                .Where(gist => !_deletedIds.Contains(gist.Id))
                .Select(gist => _overrides.TryGetValue(gist.Id, out GitHubGist? updated) ? updated : gist)
                .OrderByDescending(static gist => gist.UpdatedAt)
                .ThenBy(static gist => gist.Id, StringComparer.Ordinal)
                .ToArray();
        }

        return snapshot.Skip((page - 1) * pageSize).Take(pageSize).ToArray();
    }

    /// <summary>The edited copy, or the template the ID's number points to.</summary>
    public GitHubGist GetDetail(string gistId)
    {
        lock (_gate)
        {
            return _overrides.TryGetValue(gistId, out GitHubGist? preview)
                ? preview
                : GistPreviewData.CreateTemplate(GistPreviewData.ParseIndex(gistId));
        }
    }

    public GitHubGist Create(GitHubGistCreateRequest request)
    {
        int index = 1000 + Interlocked.Increment(ref _createSequence);
        GitHubGist created = GistPreviewData.CreateFromRequest($"preview-created-{index}", request);
        lock (_gate)
        {
            _overrides[created.Id] = created;
            _deletedIds.Remove(created.Id);
        }

        return created;
    }

    public GitHubGist Update(string gistId, GitHubGistUpdateRequest request)
    {
        lock (_gate)
        {
            GitHubGist existing = _overrides.TryGetValue(gistId, out GitHubGist? preview)
                ? preview
                : GistPreviewData.CreateTemplate(GistPreviewData.ParseIndex(gistId));
            GitHubGist updated = GistPreviewData.ApplyUpdate(existing, request);
            _overrides[gistId] = updated;
            return updated;
        }
    }

    public void Delete(string gistId)
    {
        lock (_gate)
        {
            _overrides.Remove(gistId);
            _deletedIds.Add(gistId);
        }
    }
}
