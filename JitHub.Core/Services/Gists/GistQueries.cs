using System;
using System.Net.Http;
using System.Text.Json.Serialization.Metadata;
using JitHub.Core.Models.GitHub.Gists;
using JitHub.Core.Services.GitHub;
using JitHub.Core.Services.GitHub.Caching;

namespace JitHub.Core.Services.Gists;

/// <summary>
/// Creates the cache queries for Gist pages, single Gists, the index of saved
/// pages and full raw files, with their paths and cache tags.
/// </summary>
internal static class GistQueries
{
    private static readonly TimeSpan PageIndexTtl = TimeSpan.FromDays(30);

    public static GitHubQuery<GitHubGist[]> Page(
        string accessToken,
        string userId,
        int page,
        int pageSize,
        GitHubRequestPriority priority)
    {
        string partition = GitHubAccountPartition.Resolve(accessToken, userId);
        return Create(
            accessToken,
            partition,
            $"gists?per_page={pageSize}&page={page}",
            GitHubCachePolicy.MutableResource,
            GitHubQueryJsonSerializerContext.Default.GitHubGistArray,
            [GistCacheTagPolicy.List(partition)],
            priority);
    }

    public static GitHubQuery<GitHubGist> Detail(
        string accessToken,
        string partition,
        string gistId,
        GitHubRequestPriority priority) =>
        Create(
            accessToken,
            partition,
            $"gists/{Uri.EscapeDataString(gistId)}",
            GitHubCachePolicy.MutableResource,
            GitHubQueryJsonSerializerContext.Default.GitHubGist,
            [GistCacheTagPolicy.Detail(partition, gistId)],
            priority);

    /// <summary>
    /// The index of saved pages for one page size. It's only ever read from and
    /// written to the cache, so it has no token.
    /// </summary>
    public static GitHubQuery<GistCachePageIndex> PageIndex(string partition, int pageSize)
    {
        string path = $"gists/cache-index?per_page={pageSize}";
        return new GitHubQuery<GistCachePageIndex>(
            AccessToken: string.Empty,
            UserId: GitHubAccountPartition.Require(partition),
            HttpMethod.Get,
            path,
            GitHubQueryKeys.Create(
                partition,
                HttpMethod.Get,
                path,
                acceptMediaType: null,
                GistCacheJsonSerializerContext.Default.GistCachePageIndex.Type),
            ResourceKind: "gist-cache-index",
            PageIndexTtl,
            GistCacheJsonSerializerContext.Default.GistCachePageIndex,
            (string[])[GistCacheTagPolicy.ListIndex(partition)],
            GitHubRequestPriority.BackgroundRefresh);
    }

    /// <summary>
    /// A full raw file, saved under a hash of its URL so the cache key doesn't
    /// show the owner or file name. Raw files are downloaded without a token.
    /// </summary>
    public static GitHubQuery<string> RawFile(
        string partition,
        Uri source,
        TimeSpan ttl,
        GitHubRequestPriority priority)
    {
        string identity = GistRawFileSource.CreateIdentity(source);
        string relativePath = $"gist/raw/{identity}";
        return new GitHubQuery<string>(
            AccessToken: string.Empty,
            partition,
            HttpMethod.Get,
            relativePath,
            GitHubQueryKeys.Create(
                partition,
                HttpMethod.Get,
                relativePath,
                acceptMediaType: null,
                GistCacheJsonSerializerContext.Default.String.Type),
            ResourceKind: "gist-raw-file",
            ttl,
            GistCacheJsonSerializerContext.Default.String,
            (string[])[GistCacheTagPolicy.Raw(partition, identity)],
            priority);
    }

    private static GitHubQuery<T> Create<T>(
        string accessToken,
        string userId,
        string relativePath,
        string resourceKind,
        JsonTypeInfo<T> jsonTypeInfo,
        string[] tags,
        GitHubRequestPriority priority)
        where T : class
    {
        string partition = GitHubAccountPartition.Resolve(accessToken, userId);
        return new GitHubQuery<T>(
            accessToken,
            partition,
            HttpMethod.Get,
            relativePath,
            GitHubQueryKeys.Create(partition, HttpMethod.Get, relativePath),
            resourceKind,
            GitHubCachePolicy.TtlForResource(resourceKind),
            jsonTypeInfo,
            tags,
            priority);
    }
}
