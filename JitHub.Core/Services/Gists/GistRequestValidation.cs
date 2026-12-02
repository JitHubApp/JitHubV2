using System;
using System.Linq;
using JitHub.Core.Models.GitHub.Gists;

namespace JitHub.Core.Services.Gists;

/// <summary>Checks Gist IDs and change requests before anything is sent.</summary>
internal static class GistRequestValidation
{
    public static void ValidateCreate(GitHubGistCreateRequest request)
    {
        if (request.Files.Count == 0 || request.Files.Keys.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException("A gist requires at least one named file.", nameof(request));
        }
    }

    public static void ValidateUpdate(GitHubGistUpdateRequest request)
    {
        if (request.Files.Keys.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException("Gist file names cannot be blank.", nameof(request));
        }
    }

    public static string NormalizeGistId(string gistId) => string.IsNullOrWhiteSpace(gistId)
        ? throw new ArgumentException("A gist id is required.", nameof(gistId))
        : gistId.Trim();
}
