using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using JitHub.Core.Models.Activation;
using JitHub.Core.Models.GitHub.Issues;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.Me;
using JitHub.Core.Services.PullRequests;
using JitHub.Core.Tests.TestSupport;
using Xunit;

namespace JitHub.Core.Tests.Services.PullRequests;

/// <summary>
/// Checks the state a section reports when its pages have different cache
/// states, refreshes or errors.
/// </summary>
public sealed class GitHubPullRequestQueryServicePageStateTests
{
    private const string RefreshError =
        "JitHub could not refresh this content. Existing data is still available.";

    [Fact]
    public async Task SavedRefreshError_IsShownAndMakesTheSectionPartial()
    {
        ScriptedGitHubQueryService queries = new(static _ =>
            Comments(1) with { RefreshError = new HttpRequestException("offline") });

        PullRequestPagedSection<GitHubIssueComment> result = await LoadCommentsAsync(queries);

        Assert.Single(result.Items);
        Assert.Equal(PagedDataCompleteness.Partial, result.Completeness);
        Assert.Equal(
            new PullRequestSectionState(
                CacheState.Fresh,
                ErrorMessage: RefreshError,
                Completeness: PagedDataCompleteness.Partial,
                LoadedItemCount: 1),
            result.State);
    }

    [Fact]
    public async Task SavedRefreshErrorOnALaterPage_MakesTheSectionAnError()
    {
        ScriptedGitHubQueryService queries = new(static query => PullRequestQueryScript.PageNumber(query) == 1
            ? PullRequestQueryScript.TwoPages(query)
            : PullRequestQueryScript.TwoPages(query) with { RefreshError = new HttpRequestException("offline") });

        PullRequestPagedSection<GitHubIssueComment> result = await RefreshCommentsAsync(queries);

        Assert.Equal(101, result.Items.Length);
        Assert.Equal(
            new PullRequestSectionState(
                CacheState.Error,
                ErrorMessage: RefreshError,
                Completeness: PagedDataCompleteness.Partial,
                LoadedItemCount: 101),
            result.State);
    }

    [Theory]
    [InlineData(CacheState.Fresh, CacheState.Stale, CacheState.Stale)]
    [InlineData(CacheState.Stale, CacheState.Fresh, CacheState.Stale)]
    [InlineData(CacheState.Refreshing, CacheState.Fresh, CacheState.Refreshing)]
    [InlineData(CacheState.Stale, CacheState.Refreshing, CacheState.Stale)]
    [InlineData(CacheState.Miss, CacheState.Stale, CacheState.Miss)]
    [InlineData(CacheState.Stale, CacheState.Miss, CacheState.Miss)]
    [InlineData(CacheState.Error, CacheState.Miss, CacheState.Error)]
    [InlineData(CacheState.Fresh, CacheState.Error, CacheState.Error)]
    public async Task PageStates_CombineToTheLeastCurrent(CacheState first, CacheState second, CacheState expected)
    {
        ScriptedGitHubQueryService queries = new(query => PullRequestQueryScript.PageNumber(query) == 1
            ? PullRequestQueryScript.TwoPages(query) with { CacheState = first }
            : PullRequestQueryScript.TwoPages(query) with { CacheState = second, IsRefreshInProgress = true });

        PullRequestPagedSection<GitHubIssueComment> result = await RefreshCommentsAsync(queries);

        Assert.Equal(
            new PullRequestSectionState(expected, IsRefreshInProgress: true, LoadedItemCount: 101),
            result.State);
        Assert.Equal(2, result.LoadedPageCount);
    }

    [Fact]
    public async Task FirstError_IsTheOneShown()
    {
        ScriptedGitHubQueryService queries = new(static query => PullRequestQueryScript.PageNumber(query) == 1
            ? PullRequestQueryScript.SixtyFullPages(query) with { RefreshError = new HttpRequestException("offline") }
            : throw new HttpRequestException("offline"));

        PullRequestPagedSection<GitHubIssueComment> result = await RefreshCommentsAsync(queries);

        Assert.Equal(100, result.Items.Length);
        Assert.Equal(
            new PullRequestSectionState(
                CacheState.Error,
                ErrorMessage: RefreshError,
                Completeness: PagedDataCompleteness.Partial,
                LoadedItemCount: 100),
            result.State);
    }

    [Fact]
    public async Task RefreshOnAnEarlierPage_IsStillShown()
    {
        ScriptedGitHubQueryService queries = new(static query => PullRequestQueryScript.PageNumber(query) == 1
            ? PullRequestQueryScript.TwoPages(query) with { IsRefreshInProgress = true }
            : PullRequestQueryScript.TwoPages(query));

        PullRequestPagedSection<GitHubIssueComment> result = await RefreshCommentsAsync(queries);

        Assert.Equal(
            new PullRequestSectionState(CacheState.Fresh, IsRefreshInProgress: true, LoadedItemCount: 101),
            result.State);
    }

    private static Task<PullRequestPagedSection<GitHubIssueComment>> LoadCommentsAsync(ScriptedGitHubQueryService queries) =>
        CreateService(queries).GetAllPullRequestCommentsAsync("token", "42", "octo", "app", 17);

    private static Task<PullRequestPagedSection<GitHubIssueComment>> RefreshCommentsAsync(ScriptedGitHubQueryService queries) =>
        CreateService(queries).RefreshAllPullRequestCommentsAsync("token", "42", "octo", "app", 17);

    private static ScriptedGitHubResponse Comments(params long[] ids) =>
        new(ids.Select(static id => new GitHubIssueComment { Id = id }).ToArray());

    private static GitHubPullRequestQueryService CreateService(ScriptedGitHubQueryService queries) =>
        new(queries, new LaunchOptions());
}
