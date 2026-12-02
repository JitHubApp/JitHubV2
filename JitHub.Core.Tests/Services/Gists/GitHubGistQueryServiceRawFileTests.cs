using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Services.Gists;
using JitHub.Core.Services.GitHub;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.GitHub.Transport;
using JitHub.Core.Tests.TestSupport;
using Xunit;
using static JitHub.Core.Tests.TestSupport.GistQueryServiceHarness;

namespace JitHub.Core.Tests.Services.Gists;

/// <summary>
/// Covers downloading full Gist files from GitHub's raw file host: when the
/// saved copy is used, redirects, text decoding and address checks.
/// </summary>
public sealed class GitHubGistQueryServiceRawFileTests
{
    private static readonly DateTimeOffset LastModified = new(2026, 7, 20, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(QueryFetchPolicy.CacheFirst, CacheState.Stale)]
    [InlineData(QueryFetchPolicy.CacheFirst, CacheState.Fresh)]
    [InlineData(QueryFetchPolicy.StaleFirst, CacheState.Fresh)]
    public async Task RawFile_SavedCopyIsUsedWithoutRefreshing(QueryFetchPolicy fetchPolicy, CacheState cacheState)
    {
        GistQueryServiceHarness harness = new(http: static _ => Text("downloaded"));
        harness.Cache.Seed("42", RawPath(), "saved", cacheState);

        CachedResult<string> result = await harness.Service.GetRawFileAsync("42", RawUrl, fetchPolicy);
        await harness.Service.DrainBackgroundWorkAsync();

        Assert.Equal("saved", result.Value);
        Assert.Equal(cacheState, result.CacheState);
        Assert.False(result.IsRefreshInProgress);
        Assert.Empty(harness.Http.Requests);
    }

    [Theory]
    [InlineData(QueryFetchPolicy.StaleFirst, CacheState.Stale)]
    [InlineData(QueryFetchPolicy.RefreshInBackground, CacheState.Fresh)]
    [InlineData(QueryFetchPolicy.RefreshInBackground, CacheState.Stale)]
    public async Task RawFile_SavedCopyIsRefreshedInTheBackground(QueryFetchPolicy fetchPolicy, CacheState cacheState)
    {
        GistQueryServiceHarness harness = new(http: static _ => Text("downloaded"));
        harness.Cache.Seed("42", RawPath(), "saved", cacheState);

        CachedResult<string> result = await harness.Service.GetRawFileAsync("42", RawUrl, fetchPolicy);
        await harness.Service.DrainBackgroundWorkAsync();

        Assert.Equal("saved", result.Value);
        Assert.True(result.IsRefreshInProgress);
        Assert.Single(harness.Http.Requests);
        RecordedQueueRequest queued = Assert.Single(harness.Queue.Requests);
        Assert.Equal("42", queued.AccountPartition);
        Assert.Equal(GitHubRequestPriority.BackgroundRefresh, queued.Priority);
        Assert.True(harness.Cache.TryGetValue("42", RawPath(), out object? saved));
        Assert.Equal("downloaded", saved);
    }

    [Theory]
    [InlineData(QueryFetchPolicy.StaleFirst)]
    [InlineData(QueryFetchPolicy.CacheFirst)]
    [InlineData(QueryFetchPolicy.RefreshInBackground)]
    [InlineData(QueryFetchPolicy.NetworkOnly)]
    public async Task RawFile_WithoutASavedCopyDownloadsStraightAway(QueryFetchPolicy fetchPolicy)
    {
        GistQueryServiceHarness harness = new(http: static _ => Text("downloaded"));

        CachedResult<string> result = await harness.Service.GetRawFileAsync(
            "42",
            RawUrl,
            fetchPolicy,
            GitHubRequestPriority.UserInitiated);

        Assert.Equal("downloaded", result.Value);
        Assert.Equal(CacheState.Fresh, result.CacheState);
        Assert.False(result.IsRefreshInProgress);
        RecordedHttpRequest request = Assert.Single(harness.Http.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(RawUrl, request.Uri.AbsoluteUri);
        Assert.Null(request.Authorization);
        Assert.Equal("JitHub/1.0", request.UserAgent);
        Assert.Null(request.IfNoneMatch);
        Assert.Null(request.IfModifiedSince);
        Assert.Equal(
            [new RecordedQueueRequest(
                "42",
                GitHubQueryKeys.CreateDedupeKey("42", HttpMethod.Get, RawPath(), null, typeof(string)),
                GitHubRequestPriority.UserInitiated)],
            harness.Queue.Requests);
    }

    [Fact]
    public async Task RawFile_NetworkOnlySendsTheSavedCopysValidators()
    {
        GistQueryServiceHarness harness = new(http: static _ => Text("downloaded"));
        harness.Cache.Seed("42", RawPath(), "saved", CacheState.Fresh, "\"v1\"", LastModified);

        CachedResult<string> result = await harness.Service.GetRawFileAsync("42", RawUrl, QueryFetchPolicy.NetworkOnly);

        Assert.Equal("downloaded", result.Value);
        RecordedHttpRequest request = Assert.Single(harness.Http.Requests);
        Assert.Equal("\"v1\"", request.IfNoneMatch);
        Assert.Equal(LastModified, request.IfModifiedSince);
    }

    [Fact]
    public async Task RawFile_NotModifiedKeepsTheSavedCopy()
    {
        GistQueryServiceHarness harness = new(http: static _ => new HttpResponseMessage(HttpStatusCode.NotModified));
        harness.Cache.Seed("42", RawPath(), "saved", CacheState.Stale, "\"v1\"");

        CachedResult<string> result = await harness.Service.GetRawFileAsync("42", RawUrl, QueryFetchPolicy.NetworkOnly);

        Assert.Equal("saved", result.Value);
        Assert.Equal(CacheState.Fresh, result.CacheState);
        Assert.Equal(1, harness.Cache.RevalidationCount);
        Assert.Empty(harness.Cache.Writes);
    }

    [Fact]
    public async Task RawFile_NotModifiedWithoutASavedCopyIsAnError()
    {
        GistQueryServiceHarness harness = new(http: static _ => new HttpResponseMessage(HttpStatusCode.NotModified));

        await Assert.ThrowsAsync<InvalidDataException>(
            () => harness.Service.GetRawFileAsync("42", RawUrl, QueryFetchPolicy.NetworkOnly));
    }

    [Fact]
    public async Task RawFile_SavesTheDownloadWithItsValidators()
    {
        GistQueryServiceHarness harness = new(
            http: static _ =>
            {
                HttpResponseMessage response = Text("downloaded");
                response.Headers.ETag = new EntityTagHeaderValue("\"abc\"");
                response.Content.Headers.LastModified = LastModified;
                return response;
            },
            rawFileTtl: TimeSpan.FromHours(2));

        CachedResult<string> result = await harness.Service.GetRawFileAsync("42", RawUrl);

        Assert.Equal("\"abc\"", result.ETag);
        Assert.Equal(LastModified, result.LastModified);
        Assert.Equal(result.FetchedAt!.Value.AddHours(2), result.StaleAfter);
        RecordedCacheWrite write = Assert.Single(harness.Cache.Writes);
        Assert.Equal(string.Empty, write.AccessToken);
        Assert.Equal("42", write.UserId);
        Assert.Equal(RawPath(), write.RelativePath);
        Assert.Equal("gist-raw-file", write.ResourceKind);
        Assert.Equal(TimeSpan.FromHours(2), write.Ttl);
        Assert.Equal([GistCacheTagPolicy.Raw("42", RawPath()["gist/raw/".Length..])], write.Tags);
        Assert.Equal(GitHubRequestPriority.Visible, write.Priority);
        Assert.Equal("downloaded", write.Value);
        Assert.Equal("\"abc\"", write.ETag);
        Assert.Equal(LastModified, write.LastModified);
    }

    [Fact]
    public async Task RawFile_FollowsUpToThreeRedirectsWithinTheRawHost()
    {
        Uri[] locations =
        [
            new("/octo/id/raw/revision/second.txt", UriKind.Relative),
            new("https://gist.githubusercontent.com/octo/id/raw/revision/third.txt", UriKind.Absolute),
            new("fourth.txt", UriKind.Relative)
        ];
        int count = 0;
        GistQueryServiceHarness harness = new(http: _ =>
        {
            int index = count++;
            return index < locations.Length
                ? Redirect(HttpStatusCode.Found, locations[index])
                : Text("final");
        });
        harness.Cache.Seed("42", RawPath(), "saved", CacheState.Stale, "\"v1\"", LastModified);

        CachedResult<string> result = await harness.Service.GetRawFileAsync("42", RawUrl, QueryFetchPolicy.NetworkOnly);

        Assert.Equal("final", result.Value);
        Assert.Equal(
            [
                RawUrl,
                "https://gist.githubusercontent.com/octo/id/raw/revision/second.txt",
                "https://gist.githubusercontent.com/octo/id/raw/revision/third.txt",
                "https://gist.githubusercontent.com/octo/id/raw/revision/fourth.txt"
            ],
            harness.Http.Requests.Select(static request => request.Uri.AbsoluteUri));
        Assert.Equal("\"v1\"", harness.Http.Requests[0].IfNoneMatch);
        Assert.Equal(LastModified, harness.Http.Requests[0].IfModifiedSince);
        Assert.All(harness.Http.Requests.Skip(1), static request =>
        {
            Assert.Null(request.IfNoneMatch);
            Assert.Null(request.IfModifiedSince);
        });
        Assert.True(harness.Cache.TryGetValue("42", RawPath(), out object? saved));
        Assert.Equal("final", saved);
    }

    [Fact]
    public async Task RawFile_StopsAfterThreeRedirects()
    {
        GistQueryServiceHarness harness = new(http: static _ => Redirect(HttpStatusCode.Found, new Uri(RawUrl)));

        GitHubApiException exception = await Assert.ThrowsAsync<GitHubApiException>(
            () => harness.Service.GetRawFileAsync("42", RawUrl));

        Assert.Equal(HttpStatusCode.Found, exception.StatusCode);
        Assert.Equal(4, harness.Http.Requests.Count);
        Assert.Empty(harness.Cache.Writes);
    }

    [Fact]
    public async Task RawFile_RedirectWithoutALocationIsAnError()
    {
        GistQueryServiceHarness harness = new(http: static _ => new HttpResponseMessage(HttpStatusCode.Redirect));

        GitHubApiException exception = await Assert.ThrowsAsync<GitHubApiException>(
            () => harness.Service.GetRawFileAsync("42", RawUrl));

        Assert.Equal(HttpStatusCode.Redirect, exception.StatusCode);
        Assert.Single(harness.Http.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.MovedPermanently)]
    [InlineData(HttpStatusCode.Found)]
    [InlineData(HttpStatusCode.SeeOther)]
    [InlineData(HttpStatusCode.TemporaryRedirect)]
    [InlineData(HttpStatusCode.PermanentRedirect)]
    public async Task RawFile_FollowsEachRedirectStatus(HttpStatusCode status)
    {
        int count = 0;
        GistQueryServiceHarness harness = new(http: _ => count++ == 0
            ? Redirect(status, new Uri("https://gist.githubusercontent.com/octo/id/raw/revision/moved.txt"))
            : Text("moved"));

        CachedResult<string> result = await harness.Service.GetRawFileAsync("42", RawUrl);

        Assert.Equal("moved", result.Value);
        Assert.Equal(2, harness.Http.Requests.Count);
    }

    [Theory]
    [InlineData(HttpStatusCode.MultipleChoices)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task RawFile_OtherStatusesAreApiFailures(HttpStatusCode status)
    {
        GistQueryServiceHarness harness = new(http: _ => Redirect(
            status,
            new Uri("https://gist.githubusercontent.com/octo/id/raw/revision/moved.txt")));

        GitHubApiException exception = await Assert.ThrowsAsync<GitHubApiException>(
            () => harness.Service.GetRawFileAsync("42", RawUrl));

        Assert.Equal(status, exception.StatusCode);
        Assert.Equal($"GitHub returned HTTP {(int)status} while loading the Gist file.", exception.Message);
        Assert.Single(harness.Http.Requests);
        Assert.Empty(harness.Cache.Writes);
    }

    [Theory]
    [InlineData("iso-8859-1", "iso-8859-1", false, "café")]
    [InlineData("utf-8", "\"utf-8\"", false, "café")]
    [InlineData("utf-8", "x-unknown", false, "café")]
    [InlineData("utf-8", null, false, "café")]
    [InlineData("utf-16", null, true, "café")]
    [InlineData("iso-8859-1", null, false, "caf�")]
    public async Task RawFile_DecodesTheDeclaredCharacterSet(
        string encodingName,
        string? charset,
        bool withByteOrderMark,
        string expected)
    {
        Encoding encoding = Encoding.GetEncoding(encodingName);
        byte[] bytes = (withByteOrderMark ? encoding.GetPreamble() : [])
            .Concat(encoding.GetBytes("café"))
            .ToArray();
        GistQueryServiceHarness harness = new(http: _ =>
        {
            ByteArrayContent content = new(bytes);
            content.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
            if (charset is not null)
            {
                content.Headers.ContentType.CharSet = charset;
            }

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        });

        string text = await harness.Service.GetRawFileContentAsync("42", RawUrl);

        Assert.Equal(expected, text);
    }

    [Theory]
    [InlineData("0.1.2.3")]
    [InlineData("10.0.0.1")]
    [InlineData("100.64.0.1")]
    [InlineData("100.127.255.255")]
    [InlineData("127.0.0.1")]
    [InlineData("169.254.1.1")]
    [InlineData("172.16.0.1")]
    [InlineData("172.31.255.255")]
    [InlineData("192.0.0.1")]
    [InlineData("192.0.2.1")]
    [InlineData("192.88.99.1")]
    [InlineData("192.168.1.1")]
    [InlineData("198.18.0.1")]
    [InlineData("198.19.255.255")]
    [InlineData("198.51.100.1")]
    [InlineData("203.0.113.1")]
    [InlineData("224.0.0.1")]
    [InlineData("255.255.255.255")]
    [InlineData("::")]
    [InlineData("::1")]
    [InlineData("fe80::1")]
    [InlineData("fec0::1")]
    [InlineData("ff02::1")]
    [InlineData("2001:db8::1")]
    [InlineData("fc00::1")]
    [InlineData("fd12:3456::1")]
    [InlineData("::ffff:10.0.0.1")]
    [InlineData("::ffff:127.0.0.1")]
    public async Task RawFile_RejectsLocalAndReservedAddresses(string address)
    {
        GistQueryServiceHarness harness = new(
            http: static _ => Text("unused"),
            resolveHost: (_, _) => Task.FromResult(new[] { IPAddress.Parse(address) }));

        await Assert.ThrowsAsync<InvalidDataException>(() => harness.Service.GetRawFileAsync("42", RawUrl));

        Assert.Empty(harness.Http.Requests);
    }

    [Theory]
    [InlineData("1.1.1.1")]
    [InlineData("100.63.255.255")]
    [InlineData("100.128.0.0")]
    [InlineData("126.255.255.255")]
    [InlineData("169.253.0.1")]
    [InlineData("172.15.255.255")]
    [InlineData("172.32.0.1")]
    [InlineData("192.0.1.1")]
    [InlineData("192.88.98.1")]
    [InlineData("192.169.0.1")]
    [InlineData("198.17.0.1")]
    [InlineData("198.20.0.1")]
    [InlineData("198.51.101.1")]
    [InlineData("203.0.114.1")]
    [InlineData("223.255.255.255")]
    [InlineData("2606:4700::1111")]
    [InlineData("2001:db9::1")]
    [InlineData("fe00::1")]
    [InlineData("::ffff:8.8.8.8")]
    public async Task RawFile_AllowsPublicAddresses(string address)
    {
        GistQueryServiceHarness harness = new(
            http: static _ => Text("downloaded"),
            resolveHost: (_, _) => Task.FromResult(new[] { IPAddress.Parse(address) }));

        CachedResult<string> result = await harness.Service.GetRawFileAsync("42", RawUrl);

        Assert.Equal("downloaded", result.Value);
    }

    [Fact]
    public async Task RawFile_RejectsALookupWithAnyLocalAddress()
    {
        GistQueryServiceHarness harness = new(
            http: static _ => Text("unused"),
            resolveHost: static (_, _) => Task.FromResult(new[] { IPAddress.Parse("8.8.8.8"), IPAddress.Parse("10.0.0.1") }));

        await Assert.ThrowsAsync<InvalidDataException>(() => harness.Service.GetRawFileAsync("42", RawUrl));
    }

    [Fact]
    public async Task RawFile_RejectsHostsThatCannotBeLookedUpSafely()
    {
        foreach (Func<string, CancellationToken, Task<IPAddress[]>> resolve in new Func<string, CancellationToken, Task<IPAddress[]>>[]
        {
            static (_, _) => Task.FromException<IPAddress[]>(new SocketException((int)SocketError.HostNotFound)),
            static (_, _) => Task.FromException<IPAddress[]>(new ArgumentException("Bad host.")),
            static (_, _) => Task.FromResult(Array.Empty<IPAddress>())
        })
        {
            GistQueryServiceHarness harness = new(http: static _ => Text("unused"), resolveHost: resolve);

            await Assert.ThrowsAsync<InvalidDataException>(() => harness.Service.GetRawFileAsync("42", RawUrl));

            Assert.Empty(harness.Http.Requests);
        }
    }

    [Fact]
    public async Task RawFile_OtherLookupFailuresAreNotHidden()
    {
        GistQueryServiceHarness harness = new(
            http: static _ => Text("unused"),
            resolveHost: static (_, _) => Task.FromException<IPAddress[]>(new InvalidOperationException("Resolver broke.")));

        await Assert.ThrowsAsync<InvalidOperationException>(() => harness.Service.GetRawFileAsync("42", RawUrl));
    }

    [Fact]
    public async Task RawFile_ChecksEveryRedirectDestination()
    {
        int lookups = 0;
        GistQueryServiceHarness harness = new(
            http: static _ => Redirect(HttpStatusCode.Found, new Uri("/octo/id/raw/revision/second.txt", UriKind.Relative)),
            resolveHost: (host, _) =>
            {
                Assert.Equal("gist.githubusercontent.com", host);
                return Task.FromResult(new[] { IPAddress.Parse(++lookups == 1 ? "8.8.8.8" : "10.0.0.1") });
            });

        await Assert.ThrowsAsync<InvalidDataException>(() => harness.Service.GetRawFileAsync("42", RawUrl));

        Assert.Equal(2, lookups);
        Assert.Single(harness.Http.Requests);
    }

    [Fact]
    public async Task RawFile_SkipsAddressChecksWhenTheyAreTurnedOff()
    {
        GistQueryServiceHarness harness = new(
            http: static _ => Text("downloaded"),
            resolveHost: static (_, _) => throw new InvalidOperationException("Lookups are off."),
            validateDnsBeforeRequest: false);

        CachedResult<string> result = await harness.Service.GetRawFileAsync("42", RawUrl);

        Assert.Equal("downloaded", result.Value);
    }

    [Fact]
    public async Task RawFile_NormalizesTheUrlBeforeDownloadingAndCaching()
    {
        GistQueryServiceHarness harness = new(http: static _ => Text("downloaded"));

        await harness.Service.GetRawFileAsync(
            "42",
            "  https://GIST.githubusercontent.com:443/octo/id/raw/revision/file.txt#section  ");

        Assert.Equal(RawUrl, Assert.Single(harness.Http.Requests).Uri.AbsoluteUri);
        Assert.Equal(RawPath(), Assert.Single(harness.Cache.Writes).RelativePath);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a url")]
    [InlineData("http://gist.githubusercontent.com/octo/id/raw/file.txt")]
    [InlineData("https://example.com/octo/id/raw/file.txt")]
    [InlineData("https://user@gist.githubusercontent.com/octo/id/raw/file.txt")]
    [InlineData("https://gist.githubusercontent.com:8443/octo/id/raw/file.txt")]
    public async Task RawFile_RejectsUntrustedUrlsBeforeTheAccount(string? rawUrl)
    {
        GistQueryServiceHarness harness = new(http: static _ => Text("unused"));

        ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Service.GetRawFileAsync("current", rawUrl!));

        Assert.Equal("rawUrl", exception.ParamName);
        Assert.Empty(harness.Cache.Reads);
    }

    [Fact]
    public async Task RawFile_RequiresAStableAccount()
    {
        GistQueryServiceHarness harness = new(http: static _ => Text("unused"));

        ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Service.GetRawFileAsync("current", RawUrl));

        Assert.Equal("userId", exception.ParamName);
        Assert.Empty(harness.Cache.Reads);
    }

    [Fact]
    public async Task RawFileContent_UsesAFreshSavedCopy()
    {
        GistQueryServiceHarness harness = new(http: static _ => Text("downloaded"));
        harness.Cache.Seed("42", RawPath(), "saved");

        string content = await harness.Service.GetRawFileContentAsync("42", RawUrl);
        await harness.Service.DrainBackgroundWorkAsync();

        Assert.Equal("saved", content);
        Assert.Empty(harness.Http.Requests);
    }

    [Fact]
    public async Task RawFileContent_RefreshesAStaleSavedCopyInTheBackground()
    {
        GistQueryServiceHarness harness = new(http: static _ => Text("downloaded"));
        harness.Cache.Seed("42", RawPath(), "saved", CacheState.Stale);

        string content = await harness.Service.GetRawFileContentAsync("42", RawUrl);
        await harness.Service.DrainBackgroundWorkAsync();

        Assert.Equal("saved", content);
        Assert.Single(harness.Http.Requests);
        Assert.Equal(GitHubRequestPriority.BackgroundRefresh, Assert.Single(harness.Queue.Requests).Priority);
    }

    [Fact]
    public async Task RawFile_BackgroundRefreshFailureDoesNotFailDraining()
    {
        GistQueryServiceHarness harness = new(http: static _ => throw new HttpRequestException("Offline."));
        harness.Cache.Seed("42", RawPath(), "saved", CacheState.Stale);

        CachedResult<string> result = await harness.Service.GetRawFileAsync("42", RawUrl);
        await harness.Service.DrainBackgroundWorkAsync().WaitAsync(AsyncTestWait.HangGuard);

        Assert.Equal("saved", result.Value);
        Assert.Single(harness.Http.Requests);
    }

    [Fact]
    public async Task RawFile_DrainingStopsWhenItsCallerCancels()
    {
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        ScriptedHttpMessageHandler http = new(async (_, cancellationToken) =>
        {
            await release.Task.WaitAsync(cancellationToken);
            return Text("downloaded");
        });
        GistQueryServiceHarness harness = new(respond: null, http);
        harness.Cache.Seed("42", RawPath(), "saved", CacheState.Stale);

        await harness.Service.GetRawFileAsync("42", RawUrl);
        using CancellationTokenSource cancelled = new();
        cancelled.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => harness.Service.DrainBackgroundWorkAsync(cancelled.Token));

        release.SetResult();
        await harness.Service.DrainBackgroundWorkAsync().WaitAsync(AsyncTestWait.HangGuard);
        Assert.True(harness.Cache.TryGetValue("42", RawPath(), out object? saved));
        Assert.Equal("downloaded", saved);
    }

    private static HttpResponseMessage Redirect(HttpStatusCode status, Uri location)
    {
        HttpResponseMessage response = new(status);
        response.Headers.Location = location;
        return response;
    }
}
