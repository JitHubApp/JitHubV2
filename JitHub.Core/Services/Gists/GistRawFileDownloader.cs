using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.GitHub.Transport;

namespace JitHub.Core.Services.Gists;

/// <summary>
/// Downloads full raw files without a token. Follows up to three redirects
/// within the raw host, and can check each host's addresses first.
/// </summary>
internal sealed class GistRawFileDownloader
{
    private const int MaximumRedirects = 3;
    private readonly HttpClient _httpClient;
    private readonly Func<string, CancellationToken, Task<IPAddress[]>> _hostAddressResolver;
    private readonly bool _validateDnsBeforeRequest;

    public GistRawFileDownloader(
        HttpClient httpClient,
        Func<string, CancellationToken, Task<IPAddress[]>> hostAddressResolver,
        bool validateDnsBeforeRequest)
    {
        _httpClient = httpClient;
        _hostAddressResolver = hostAddressResolver;
        _validateDnsBeforeRequest = validateDnsBeforeRequest;
    }

    /// <summary>
    /// Downloads <paramref name="source"/>. The first request sends the saved
    /// copy's validators, so GitHub can answer that it hasn't changed.
    /// </summary>
    public async Task<GitHubRestResponse<string>> DownloadAsync(
        Uri source,
        CachedResult<string>? cached,
        CancellationToken cancellationToken)
    {
        Uri current = source;
        for (int redirect = 0; redirect <= MaximumRedirects; redirect++)
        {
            if (_validateDnsBeforeRequest)
            {
                await EnsurePublicNetworkDestinationAsync(current, cancellationToken).ConfigureAwait(false);
            }

            using HttpRequestMessage request = CreateRequest(current, redirect == 0 ? cached : null);
            using HttpResponseMessage response = await _httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotModified)
            {
                return CreateResponse(
                    response.StatusCode,
                    content: null,
                    response.Headers.ETag?.ToString() ?? cached?.ETag,
                    response.Content.Headers.LastModified ?? cached?.LastModified);
            }

            if (IsRedirect(response.StatusCode))
            {
                Uri? location = response.Headers.Location;
                if (location is null || redirect == MaximumRedirects)
                {
                    throw new GitHubApiException(response.StatusCode, "The full Gist file redirected to an invalid location.");
                }

                current = GistRawFileSource.Normalize(location.IsAbsoluteUri ? location.AbsoluteUri : new Uri(current, location).AbsoluteUri);
                continue;
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new GitHubApiException(response.StatusCode, $"GitHub returned HTTP {(int)response.StatusCode} while loading the Gist file.");
            }

            string content = await GistRawFileContent.ReadTextAsync(response.Content, cancellationToken).ConfigureAwait(false);
            return CreateResponse(
                response.StatusCode,
                content,
                response.Headers.ETag?.ToString(),
                response.Content.Headers.LastModified);
        }

        throw new InvalidOperationException("The full Gist file could not be loaded.");
    }

    private static HttpRequestMessage CreateRequest(Uri uri, CachedResult<string>? validators)
    {
        HttpRequestMessage request = new(HttpMethod.Get, uri);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("JitHub", "1.0"));
        if (!string.IsNullOrWhiteSpace(validators?.ETag) &&
            EntityTagHeaderValue.TryParse(validators.ETag, out EntityTagHeaderValue? entityTag))
        {
            request.Headers.IfNoneMatch.Add(entityTag);
        }

        if (validators?.LastModified is DateTimeOffset lastModified)
        {
            request.Headers.IfModifiedSince = lastModified;
        }

        return request;
    }

    private static GitHubRestResponse<string> CreateResponse(
        HttpStatusCode statusCode,
        string? content,
        string? eTag,
        DateTimeOffset? lastModified) =>
        new(
            statusCode,
            content,
            IsNotModified: content is null,
            eTag,
            lastModified,
            Link: null,
            RateLimitRemaining: null,
            RateLimitReset: null,
            RetryAfter: null,
            DateTimeOffset.UtcNow);

    private async Task EnsurePublicNetworkDestinationAsync(Uri uri, CancellationToken cancellationToken)
    {
        IPAddress[] addresses;
        try
        {
            addresses = await _hostAddressResolver(uri.DnsSafeHost, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is SocketException or ArgumentException)
        {
            throw new InvalidDataException("The Gist raw-file host could not be resolved safely.", ex);
        }

        if (addresses.Length == 0 || addresses.Any(GistNetworkAddressPolicy.IsPrivate))
        {
            throw new InvalidDataException("The Gist raw-file host resolves to a local or private destination.");
        }
    }

    private static bool IsRedirect(HttpStatusCode statusCode) =>
        statusCode is HttpStatusCode.MovedPermanently or
            HttpStatusCode.Redirect or
            HttpStatusCode.RedirectMethod or
            HttpStatusCode.TemporaryRedirect or
            HttpStatusCode.PermanentRedirect;
}
