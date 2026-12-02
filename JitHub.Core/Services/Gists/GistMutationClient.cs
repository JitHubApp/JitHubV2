using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Helpers;
using JitHub.Core.Models.GitHub;
using JitHub.Core.Services.GitHub;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.GitHub.Transport;

namespace JitHub.Core.Services.Gists;

/// <summary>
/// Sends Gist changes to GitHub's API on the account's mutation lane, with
/// the account's token.
/// </summary>
internal sealed class GistMutationClient
{
    private readonly IGitHubRequestQueue _requestQueue;
    private readonly HttpClient _httpClient;

    public GistMutationClient(IGitHubRequestQueue requestQueue, HttpClient httpClient)
    {
        _requestQueue = requestQueue;
        _httpClient = httpClient;
    }

    /// <summary>
    /// Sends <paramref name="content"/> and reads the Gist GitHub returns.
    /// Disposes the content when done.
    /// </summary>
    public async Task<T> SendJsonAsync<T>(
        string accessToken,
        string userId,
        HttpMethod method,
        string path,
        HttpContent content,
        JsonTypeInfo<T> responseType,
        string operation,
        CancellationToken cancellationToken)
        where T : class
    {
        string partition = GitHubAccountPartition.Require(userId);
        try
        {
            return await _requestQueue.EnqueueForAccountAsync(
                partition,
                $"{partition}:gist:{operation}",
                GitHubRequestPriority.Mutation,
                async token =>
                {
                    using HttpRequestMessage message = CreateRequest(accessToken, method, path, content);
                    using HttpResponseMessage response = await _httpClient.SendAsync(
                        message,
                        HttpCompletionOption.ResponseHeadersRead,
                        token);
                    await EnsureSuccessAsync(response, token);
                    T? value = await response.Content.ReadFromJsonAsync(responseType, token);
                    return value ?? throw new GitHubApiException(response.StatusCode, "GitHub returned an empty gist response.");
                },
                cancellationToken);
        }
        finally
        {
            content.Dispose();
        }
    }

    public Task DeleteAsync(
        string accessToken,
        string userId,
        string gistId,
        CancellationToken cancellationToken)
    {
        string partition = GitHubAccountPartition.Require(userId);
        return _requestQueue.EnqueueForAccountAsync(
            partition,
            $"{partition}:gist:delete-{gistId}",
            GitHubRequestPriority.Mutation,
            async token =>
            {
                using HttpRequestMessage message = CreateRequest(
                    accessToken,
                    HttpMethod.Delete,
                    $"gists/{Uri.EscapeDataString(gistId)}",
                    content: null);
                using HttpResponseMessage response = await _httpClient.SendAsync(
                    message,
                    HttpCompletionOption.ResponseHeadersRead,
                    token);
                await EnsureSuccessAsync(response, token);
                return true;
            },
            cancellationToken);
    }

    private static HttpRequestMessage CreateRequest(
        string accessToken,
        HttpMethod method,
        string path,
        HttpContent? content)
    {
        HttpRequestMessage request = new(method, path) { Content = content };
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("JitHub", "1.0"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return request;
    }

    // GitHub's own error message is reported, not shown. Cancellation while
    // reading the error stays a cancellation.
    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        string message;
        try
        {
            GitHubApiError? error = await response.Content.ReadFromJsonAsync(
                GitHubJsonSerializerContext.Default.GitHubApiError,
                cancellationToken);
            message = string.IsNullOrWhiteSpace(error?.Message)
                ? $"GitHub returned HTTP {(int)response.StatusCode}."
                : UserFacingError.ForInternalMessage(
                    error.Message,
                    UserFacingErrorKind.Action,
                    "gist-api");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or IOException)
        {
            message = $"GitHub returned HTTP {(int)response.StatusCode}.";
        }

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new GitHubAuthenticationException(
                message, response.RequestMessage?.Headers.Authorization?.Parameter);
        }

        throw new GitHubApiException(response.StatusCode, message);
    }
}
