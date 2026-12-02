using System;
using System.Collections.Generic;
using System.Linq;
using JitHub.Core.Models.GitHub.Gists;
using JitHub.Core.Models.GitHub.Users;

namespace JitHub.Core.Services.Gists;

/// <summary>Builds the demo Gists shown when no one is signed in.</summary>
internal static class GistPreviewData
{
    /// <summary>The numbered demo Gist. The six templates repeat in order.</summary>
    public static GitHubGist CreateTemplate(int index)
    {
        string id = $"preview-gist-{index:D3}";
        int templateIndex = (index - 1) % 6;
        string[] descriptions =
        [
            "Release checklist",
            "Helpful PowerShell commands",
            "Repository query example",
            "Markdown table example",
            "Package verification script",
            "Search filter sample"
        ];
        string[] filenames =
        [
            "release-checklist.md",
            "release-tools.ps1",
            "repository-query.cs",
            "markdown-table.md",
            "verify-package.ps1",
            "search-filter.cs"
        ];
        string[] contents =
        [
            "# Release checklist\n\n- Review open pull requests\n- Verify the Windows package\n- Publish release notes",
            "Get-ChildItem .\\artifacts | Sort-Object LastWriteTime -Descending",
            "public static string RepositoryQuery(string owner, string name) => $\"{owner}/{name}\";",
            "| Area | Status |\n| --- | --- |\n| Windows package | Ready |",
            "Write-Output 'Package verification complete'",
            "public static bool Matches(string value, string query) => value.Contains(query, StringComparison.OrdinalIgnoreCase);"
        ];
        string filename = filenames[templateIndex];
        string content = contents[templateIndex];
        return new GitHubGist
        {
            Id = id,
            Description = descriptions[templateIndex],
            HtmlUrl = $"https://gist.github.com/jithub/{id}",
            ApiUrl = $"https://api.github.com/gists/{id}",
            Public = index % 4 != 0,
            CreatedAt = DateTimeOffset.UtcNow.AddDays(-index - 4),
            UpdatedAt = DateTimeOffset.UtcNow.AddHours(-index),
            Comments = index % 4,
            Owner = new GitHubActor { Login = "jithub", AvatarUrl = string.Empty },
            Files = new Dictionary<string, GitHubGistFile>(StringComparer.OrdinalIgnoreCase)
            {
                [filename] = new GitHubGistFile
                {
                    Filename = filename,
                    Language = filename.EndsWith(".cs", StringComparison.Ordinal) ? "C#" : filename.EndsWith(".md", StringComparison.Ordinal) ? "Markdown" : "PowerShell",
                    Type = "text/plain",
                    Size = content.Length,
                    Content = content
                }
            }
        };
    }

    /// <summary>The number after an ID's last dash, or 1 when there isn't one.</summary>
    public static int ParseIndex(string gistId)
    {
        string suffix = gistId.Split('-').LastOrDefault() ?? "1";
        return int.TryParse(suffix, out int index) ? Math.Max(1, index) : 1;
    }

    public static GitHubGist CreateFromRequest(string id, GitHubGistCreateRequest request)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        return new GitHubGist
        {
            Id = id,
            Description = request.Description,
            HtmlUrl = $"https://gist.github.com/jithub/{id}",
            ApiUrl = $"https://api.github.com/gists/{id}",
            Public = request.Public,
            CreatedAt = now,
            UpdatedAt = now,
            Owner = new GitHubActor { Login = "jithub" },
            Files = request.Files.ToDictionary(
                static pair => pair.Key,
                static pair => new GitHubGistFile
                {
                    Filename = pair.Key,
                    Content = pair.Value.Content,
                    Size = pair.Value.Content.Length,
                    Type = "text/plain"
                },
                StringComparer.OrdinalIgnoreCase)
        };
    }

    /// <summary>
    /// Applies an edit to <paramref name="gist"/> in place and returns it. A
    /// null file removes it; a new file name renames it.
    /// </summary>
    public static GitHubGist ApplyUpdate(GitHubGist gist, GitHubGistUpdateRequest request)
    {
        gist.Description = request.Description;
        foreach ((string originalName, GitHubGistFileUpdateRequest? update) in request.Files)
        {
            if (update is null)
            {
                gist.Files.Remove(originalName);
                continue;
            }

            string filename = string.IsNullOrWhiteSpace(update.Filename) ? originalName : update.Filename;
            gist.Files.TryGetValue(originalName, out GitHubGistFile? existingFile);
            gist.Files.Remove(originalName);
            string content = update.Content ?? existingFile?.Content ?? string.Empty;
            gist.Files[filename] = new GitHubGistFile
            {
                Filename = filename,
                Content = content,
                Size = update.Content is null ? existingFile?.Size ?? content.Length : content.Length,
                Type = existingFile?.Type ?? "text/plain",
                Language = existingFile?.Language,
                RawUrl = existingFile?.RawUrl ?? string.Empty,
                Truncated = existingFile?.Truncated ?? false
            };
        }

        gist.UpdatedAt = DateTimeOffset.UtcNow;
        return gist;
    }
}
