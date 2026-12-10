using JitHub.Core.Models.GitHub.Gists;
using JitHub.Core.Services.Gists;
using JitHub.Core.Services.GitHub.Caching;

namespace JitHub.Core.Tests.TestSupport.Gists;

/// <summary>Builds gists, files and cached libraries for Gists page tests.</summary>
internal static class GistTestData
{
    public const string SampleRawUrl = "https://gist.githubusercontent.com/octo/id/raw/revision/sample.txt";

    /// <summary>
    /// A public gist with one file, sample.txt. A truncated file holds "partial", otherwise "content".
    /// </summary>
    public static GitHubGist Gist(
        string id,
        string? description,
        bool truncated = false,
        bool isPublic = true,
        DateTimeOffset? createdAt = null,
        DateTimeOffset? updatedAt = null) => new()
        {
            Id = id,
            Description = description,
            Public = isPublic,
            CreatedAt = createdAt ?? DateTimeOffset.UtcNow.AddDays(-1),
            UpdatedAt = updatedAt ?? DateTimeOffset.UtcNow,
            Files = new Dictionary<string, GitHubGistFile>(StringComparer.OrdinalIgnoreCase)
            {
                ["sample.txt"] = new()
                {
                    Filename = "sample.txt",
                    Content = truncated ? "partial" : "content",
                    Truncated = truncated,
                    RawUrl = SampleRawUrl
                }
            }
        };

    /// <summary>A gist with exactly the given files.</summary>
    public static GitHubGist GistWithFiles(
        string id,
        string? description,
        params GitHubGistFile[] files)
    {
        GitHubGist gist = Gist(id, description);
        gist.Files = files.ToDictionary(static file => file.Filename, StringComparer.OrdinalIgnoreCase);
        return gist;
    }

    public static GitHubGistFile File(
        string filename,
        string? content,
        string? language = null,
        int size = 0,
        bool truncated = false,
        string? rawUrl = null) => new()
        {
            Filename = filename,
            Content = content,
            Language = language,
            Size = size,
            Truncated = truncated,
            RawUrl = rawUrl
        };

    /// <summary>Gists gist-001 to gist-NNN, newest update first.</summary>
    public static GitHubGist[] Library(int count, DateTimeOffset? newest = null)
    {
        DateTimeOffset start = newest ?? new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        return Enumerable.Range(1, count)
            .Select(index => Gist($"gist-{index:D3}", $"Gist {index:D3}", updatedAt: start.AddMinutes(-index)))
            .ToArray();
    }

    public static GistCachedLibrarySnapshot Cached(
        GitHubGist[] items,
        bool isComplete = true,
        CacheState cacheState = CacheState.Fresh) =>
        new(items, items.Length == 0 ? 0 : 1, isComplete, cacheState);
}
