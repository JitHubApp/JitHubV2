using System;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Services.Profile;

namespace JitHub.Core.Services.GitHub.Client;

/// <summary>
/// Owns the HttpClient that sends GitHub REST requests. Gives it GitHub's
/// address and default headers unless it already has its own.
/// </summary>
internal sealed class GitHubApiConnection
{
    private readonly HttpClient _httpClient;

    public GitHubApiConnection(HttpClient httpClient)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _httpClient.BaseAddress ??= new Uri("https://api.github.com/");
        if (!_httpClient.DefaultRequestHeaders.UserAgent.Any())
        {
            _httpClient.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("JitHub", "1.0"));
        }

        if (!_httpClient.DefaultRequestHeaders.Accept.Any())
        {
            _httpClient.DefaultRequestHeaders.Accept.Add(
                new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        }

        if (!_httpClient.DefaultRequestHeaders.Contains("X-GitHub-Api-Version"))
        {
            _httpClient.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
        }
    }

    /// <summary>Sends a request and returns when the reply's headers arrive.</summary>
    public Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

    /// <summary>Creates a GraphQL transport that sends through the same HttpClient.</summary>
    public GitHubGraphQlTransport CreateGraphQlTransport() => new(_httpClient);
}
