using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub;
using JitHub.Core.Models.GitHub.Gists;
using JitHub.Core.Services.Gists;

namespace JitHub.Core.Tests.TestSupport;

/// <summary>
/// Builds a <see cref="GitHubGistQueryService"/> on fakes the test can script
/// and inspect: queries, the request queue, the cache, the saved-change
/// journal, HTTP and address lookups.
/// </summary>
internal sealed class GistQueryServiceHarness
{
    public const string RawUrl = "https://gist.githubusercontent.com/octo/id/raw/revision/file.txt";

    public GistQueryServiceHarness(
        Func<RecordedGitHubQuery, ScriptedGitHubResponse>? respond = null,
        Func<RecordedHttpRequest, HttpResponseMessage>? http = null,
        Func<string, CancellationToken, Task<IPAddress[]>>? resolveHost = null,
        TimeSpan? rawFileTtl = null,
        bool validateDnsBeforeRequest = true)
        : this(
            respond,
            new ScriptedHttpMessageHandler(http ?? (static _ => throw new HttpRequestException("No HTTP response was scripted."))),
            resolveHost,
            rawFileTtl,
            validateDnsBeforeRequest)
    {
    }

    public GistQueryServiceHarness(
        Func<RecordedGitHubQuery, ScriptedGitHubResponse>? respond,
        ScriptedHttpMessageHandler http,
        Func<string, CancellationToken, Task<IPAddress[]>>? resolveHost = null,
        TimeSpan? rawFileTtl = null,
        bool validateDnsBeforeRequest = true)
    {
        Queries = new ScriptedGitHubQueryService(respond ?? (static _ => new ScriptedGitHubResponse(null)));
        Http = http;
        Service = new GitHubGistQueryService(
            Queries,
            Queue,
            Cache,
            new HttpClient(Http),
            resolveHost ?? ResolvePublicHostAsync,
            rawFileTtl,
            validateDnsBeforeRequest,
            Journal);
    }

    public ScriptedGitHubQueryService Queries { get; }

    public RecordingGitHubRequestQueue Queue { get; } = new();

    public MemoryGitHubCacheStore Cache { get; } = new();

    public MemoryGistMutationJournal Journal { get; } = new();

    public ScriptedHttpMessageHandler Http { get; }

    public GitHubGistQueryService Service { get; }

    public static string PagePath(int page, int pageSize) => $"gists?per_page={pageSize}&page={page}";

    public static string IndexPath(int pageSize) => $"gists/cache-index?per_page={pageSize}";

    /// <summary>The cache path of a raw file, which hashes its normalized URL.</summary>
    public static string RawPath(string normalizedUrl = RawUrl) =>
        "gist/raw/" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalizedUrl))).ToLowerInvariant();

    public static GitHubGist Gist(
        string id,
        string? description = null,
        bool isPublic = true,
        params string[] filenames) =>
        new()
        {
            Id = id,
            Description = description ?? $"Gist {id}",
            Public = isPublic,
            CreatedAt = DateTimeOffset.UnixEpoch,
            UpdatedAt = DateTimeOffset.UnixEpoch,
            Files = (filenames.Length == 0 ? [$"{id}.txt"] : filenames).ToDictionary(
                static name => name,
                static name => new GitHubGistFile { Filename = name, Content = $"content of {name}" },
                StringComparer.OrdinalIgnoreCase)
        };

    public static GitHubGist[] GistList(params string[] ids) => ids.Select(static id => Gist(id)).ToArray();

    public static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    public static HttpResponseMessage GistJson(GitHubGist gist, HttpStatusCode status = HttpStatusCode.OK) =>
        Json(status, JsonSerializer.Serialize(gist, GitHubJsonSerializerContext.Default.GitHubGist));

    public static HttpResponseMessage Text(string content) =>
        new(HttpStatusCode.OK) { Content = new StringContent(content, Encoding.UTF8, "text/plain") };

    public static GitHubGistCreateRequest CreateRequest(string description, params string[] filenames) =>
        new()
        {
            Description = description,
            Public = true,
            Files = (filenames.Length == 0 ? ["file.txt"] : filenames).ToDictionary(
                static name => name,
                static name => new GitHubGistFileWriteRequest { Content = $"content of {name}" })
        };

    private static Task<IPAddress[]> ResolvePublicHostAsync(string host, CancellationToken cancellationToken) =>
        Task.FromResult(new[] { IPAddress.Parse("8.8.8.8") });
}
