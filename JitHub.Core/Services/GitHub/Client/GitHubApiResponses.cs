using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub;
using JitHub.Core.Services.GitHub.Transport;

namespace JitHub.Core.Services.GitHub.Client;

/// <summary>
/// Reads GitHub REST replies, and turns a failed reply into the matching
/// exception with GitHub's message.
/// </summary>
internal static class GitHubApiResponses
{
    private const int MaximumGitHubErrorBodyBytes = 64 * 1024;

    public static async Task<T> ReadResponseAsync<T>(
        HttpResponseMessage response,
        JsonTypeInfo<T> jsonTypeInfo,
        string payloadName,
        CancellationToken cancellationToken)
    {
        try
        {
            T? result = await response.Content.ReadFromJsonAsync(jsonTypeInfo, cancellationToken);
            return result ?? throw new GitHubApiException(HttpStatusCode.OK, $"GitHub returned an empty {payloadName} payload.");
        }
        catch (JsonException ex)
        {
            throw new GitHubApiException(HttpStatusCode.OK, $"GitHub returned an invalid {payloadName} payload: {ex.Message}");
        }
        catch (NotSupportedException ex)
        {
            throw new GitHubApiException(HttpStatusCode.OK, $"GitHub returned an unsupported {payloadName} payload: {ex.Message}");
        }
    }

    public static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();

        GitHubApiError? error = null;
        byte[]? body = await ReadBoundedErrorBodyAsync(response.Content, cancellationToken).ConfigureAwait(false);
        if (body is not null)
        {
            try
            {
                error = JsonSerializer.Deserialize(
                    body,
                    GitHubJsonSerializerContext.Default.GitHubApiError);
            }
            catch (JsonException)
            {
                // The body isn't GitHub's JSON error, so the message names the status instead.
            }
            catch (NotSupportedException)
            {
                // The body can't be read as GitHub's error, so the message names the status instead.
            }
        }

        ThrowForFailureResponse(response, error);
    }

    private static async Task<byte[]?> ReadBoundedErrorBodyAsync(
        HttpContent content,
        CancellationToken cancellationToken)
    {
        if (content.Headers.ContentLength is long contentLength &&
            contentLength > MaximumGitHubErrorBodyBytes)
        {
            return null;
        }

        await using Stream input = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using MemoryStream output = new();
        byte[] buffer = new byte[8192];
        while (true)
        {
            int remainingWithProbe = MaximumGitHubErrorBodyBytes + 1 - checked((int)output.Length);
            int read = await input.ReadAsync(
                buffer.AsMemory(0, Math.Min(buffer.Length, remainingWithProbe)),
                cancellationToken).ConfigureAwait(false);
            if (read == 0)
                return output.ToArray();
            if (read > MaximumGitHubErrorBodyBytes - output.Length)
                return null;

            output.Write(buffer, 0, read);
        }
    }

    private static void ThrowForFailureResponse(HttpResponseMessage response, GitHubApiError? error)
    {
        string message = string.IsNullOrWhiteSpace(error?.Message)
            ? $"GitHub request failed with status code {(int)response.StatusCode}."
            : error.Message;

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new GitHubAuthenticationException(
                message, response.RequestMessage?.Headers.Authorization?.Parameter);
        }

        if (GitHubRateLimitHeaders.TryGetRateLimitRetryDelay(response, message, out TimeSpan retryDelay))
        {
            throw new GitHubRateLimitException(response.StatusCode, message, retryDelay);
        }

        throw new GitHubApiException(response.StatusCode, message);
    }
}
