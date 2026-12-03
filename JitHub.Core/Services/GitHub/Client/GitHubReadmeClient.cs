using System;
using System.Buffers;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Services.Authentication;

namespace JitHub.Core.Services.GitHub.Client;

/// <summary>
/// Reads a repository's README as GitHub renders it. When a sign-in policy
/// blocks a public README, reads it again without signing in.
/// </summary>
internal sealed class GitHubReadmeClient
{
    private readonly GitHubApiConnection _connection;

    public GitHubReadmeClient(GitHubApiConnection connection)
    {
        _connection = connection;
    }

    public async Task<string> GetRenderedReadmeHtmlAsync(
        string token,
        string owner,
        string name,
        string? gitRef = null,
        CancellationToken cancellationToken = default)
    {
        string path = BuildReadmePath(owner, name, gitRef);

        using HttpRequestMessage request = GitHubApiRequests.CreateAuthenticatedRequest(HttpMethod.Get, path, token);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github.html+json"));
        using HttpResponseMessage response = await _connection.SendAsync(
            request,
            cancellationToken).ConfigureAwait(false);

        // A GitHub App or fine-grained token can be denied access to a public
        // organization by an IP allow-list even though the same public README
        // is available without authentication. The rendered endpoint is also
        // how GitHub supplies its Camo substitutions, so treating that policy
        // denial as final leaves otherwise valid README images unavailable.
        // Retry only this read-only public representation, never an exhausted
        // or explicitly throttled request, and preserve the authenticated
        // error when the anonymous request cannot satisfy it.
        if (ShouldRetryRenderedReadmeAnonymously(response, token))
        {
            using HttpRequestMessage publicRequest = GitHubApiRequests.CreateAuthenticatedRequest(
                HttpMethod.Get,
                path,
                GitHubAuthenticationConstants.PublicAccessToken);
            publicRequest.Headers.Accept.Add(
                new MediaTypeWithQualityHeaderValue("application/vnd.github.html+json"));
            using HttpResponseMessage publicResponse = await _connection.SendAsync(
                publicRequest,
                cancellationToken).ConfigureAwait(false);
            if (publicResponse.IsSuccessStatusCode)
            {
                return await ReadRenderedReadmeHtmlAsync(publicResponse, cancellationToken)
                    .ConfigureAwait(false);
            }
        }

        await GitHubApiResponses.EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
        return await ReadRenderedReadmeHtmlAsync(response, cancellationToken).ConfigureAwait(false);
    }

    private static bool ShouldRetryRenderedReadmeAnonymously(
        HttpResponseMessage response,
        string token) =>
        !GitHubAuthenticationConstants.IsPublicAccessToken(token) &&
        response.StatusCode == HttpStatusCode.Forbidden &&
        response.Headers.RetryAfter is null &&
        (!GitHubRateLimitHeaders.TryGetInt64Header(response, "X-RateLimit-Remaining", out long remaining) || remaining > 0);

    private static string BuildReadmePath(string owner, string name, string? gitRef)
    {
        string path = $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/readme";
        if (!string.IsNullOrWhiteSpace(gitRef))
        {
            path += $"?ref={Uri.EscapeDataString(gitRef)}";
        }

        return path;
    }

    private static async Task<string> ReadRenderedReadmeHtmlAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        const int maximumRenderedReadmeBytes = 8 * 1024 * 1024;
        ArraySegment<byte> bytes = await ReadBoundedBufferAsync(
            response,
            maximumRenderedReadmeBytes,
            "Rendered README",
            cancellationToken).ConfigureAwait(false);
        return Encoding.UTF8.GetString(bytes.AsSpan());
    }

    private static async Task<ArraySegment<byte>> ReadBoundedBufferAsync(
        HttpResponseMessage response,
        int maximumBytes,
        string resourceName,
        CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength is long contentLength &&
            contentLength > maximumBytes)
        {
            throw new InvalidDataException($"{resourceName} exceeds the safe response budget.");
        }

        await using Stream stream = await response.Content
            .ReadAsStreamAsync(cancellationToken)
            .ConfigureAwait(false);
        using var buffer = new MemoryStream(
            response.Content.Headers.ContentLength is long knownLength
                ? checked((int)Math.Min(knownLength, maximumBytes))
                : 16 * 1024);
        byte[] rented = ArrayPool<byte>.Shared.Rent(64 * 1024);
        try
        {
            while (true)
            {
                int read = await stream.ReadAsync(rented, cancellationToken).ConfigureAwait(false);
                if (read == 0)
                    break;
                if (buffer.Length + read > maximumBytes)
                {
                    throw new InvalidDataException($"{resourceName} exceeds the safe response budget.");
                }

                buffer.Write(rented, 0, read);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented, clearArray: true);
        }

        if (!buffer.TryGetBuffer(out ArraySegment<byte> bytes))
        {
            throw new InvalidOperationException("The bounded response buffer is not accessible.");
        }

        return bytes;
    }
}
