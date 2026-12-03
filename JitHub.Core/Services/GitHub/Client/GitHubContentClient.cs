using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub;
using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.Services.Images;
using JitHub.Core.Services.Images.Fetching;
using JitHub.Markdown.Images.Caching;
using MarkdownRenderer.Images;

namespace JitHub.Core.Services.GitHub.Client;

/// <summary>
/// Reads repository files, folders, blobs and trees, and raw image files
/// within the caller's byte admission.
/// </summary>
internal sealed class GitHubContentClient
{
    private readonly GitHubApiConnection _connection;

    public GitHubContentClient(GitHubApiConnection connection)
    {
        _connection = connection;
    }

    public async Task<GitHubRepositoryContent> GetRepositoryContentAsync(
        string token,
        string owner,
        string name,
        string path,
        string? gitRef = null,
        CancellationToken cancellationToken = default)
    {
        string requestPath = BuildRepositoryContentsPath(owner, name, path, gitRef);
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, requestPath, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        return await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubRepositoryContent,
            "repository content",
            cancellationToken);
    }

    public async Task<GitHubImageDownload?> GetRepositoryImageContentAsync(
        string token,
        string owner,
        string name,
        string path,
        string? gitRef,
        IMarkdownImageSourceByteAdmission admission,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(admission);
        string requestPath = BuildRepositoryContentsPath(owner, name, path, gitRef);
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, requestPath, token);
        request.Headers.Accept.Clear();
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github.raw+json"));

        using HttpResponseMessage response = await _connection.SendAsync(
            request,
            cancellationToken).ConfigureAwait(false);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);

        (byte[] bytes, IDisposable? sourceByteLease) = await AdmittedImageContentReader.ReadAsync(
            response.Content,
            GitHubImageService.MaxImageBytes,
            admission,
            cancellationToken).ConfigureAwait(false);
        try
        {
            if (bytes.Length == 0)
                return null;

            GitHubImageDownload download = new(
                bytes,
                response.Content.Headers.ContentType?.MediaType,
                response.Headers.ETag?.ToString(),
                response.Content.Headers.LastModified,
                SourceByteLease: sourceByteLease);
            sourceByteLease = null;
            return download;
        }
        finally
        {
            // Completed faulted tasks must not retain bytes after admission is
            // released; successful downloads independently own the same array.
            bytes = Array.Empty<byte>();
            sourceByteLease?.Dispose();
        }
    }

    public async Task<IReadOnlyList<GitHubRepositoryContent>> GetRepositoryContentsAsync(
        string token,
        string owner,
        string name,
        string? path,
        string? gitRef = null,
        CancellationToken cancellationToken = default)
    {
        string requestPath = BuildRepositoryContentsPath(owner, name, path, gitRef);
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, requestPath, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        GitHubRepositoryContent[] contents = await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubRepositoryContentArray,
            "repository content list",
            cancellationToken);
        return contents;
    }

    public async Task<GitHubBlob> GetBlobAsync(
        string token,
        string owner,
        string name,
        string sha,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/git/blobs/{Uri.EscapeDataString(sha)}";
        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        return await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubBlob,
            "blob",
            cancellationToken);
    }

    public async Task<GitHubTree> GetTreeAsync(
        string token,
        string owner,
        string name,
        string treeSha,
        bool recursive,
        CancellationToken cancellationToken = default)
    {
        string path =
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/git/trees/{Uri.EscapeDataString(treeSha)}";
        if (recursive)
        {
            path += "?recursive=1";
        }

        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, path, token);
        using HttpResponseMessage response =
            await _connection.SendAsync(request, cancellationToken);
        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken);

        return await GitHubApiResponses.ReadResponseAsync(
            response,
            GitHubJsonSerializerContext.Default.GitHubTree,
            "git tree",
            cancellationToken);
    }

    private static string BuildRepositoryContentsPath(string owner, string name, string? path, string? gitRef)
    {
        string basePath = $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/contents";
        if (!string.IsNullOrWhiteSpace(path))
        {
            string normalizedPath = string.Join(
                "/",
                path.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.EscapeDataString));
            basePath = $"{basePath}/{normalizedPath}";
        }

        if (string.IsNullOrWhiteSpace(gitRef))
        {
            return basePath;
        }

        return $"{basePath}?ref={Uri.EscapeDataString(gitRef)}";
    }
}
