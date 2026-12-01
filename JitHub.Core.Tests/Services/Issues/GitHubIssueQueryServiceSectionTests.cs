using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using JitHub.Core.Models.GitHub.Issues;
using JitHub.Core.Models.GitHub.Users;
using JitHub.Core.Services.GitHub.Caching;
using JitHub.Core.Services.GitHub.Transport;
using JitHub.Core.Services.Issues;
using JitHub.Core.Services.Me;
using JitHub.Core.Tests.TestSupport;
using Xunit;

namespace JitHub.Core.Tests.Services.Issues;

/// <summary>
/// Checks how loading a section of an issue ends and what it keeps, and how the
/// sections are combined.
/// </summary>
public sealed class GitHubIssueQueryServiceSectionTests
{
    private const string LoadingError = "JitHub could not load this content. Try again.";
    private const string RefreshError =
        "JitHub could not refresh this content. Existing data is still available.";

    [Fact]
    public async Task FirstPageFailure_IsALoadingError()
    {
        ScriptedGitHubQueryService queries = new(static _ => throw new HttpRequestException("offline"));

        IssuePagedSection<GitHubIssueComment> result = await LoadCommentsAsync(queries);

        Assert.Empty(result.Items);
        Assert.Equal(
            new IssueSectionState(
                CacheState.Error,
                ErrorMessage: LoadingError,
                Completeness: PagedDataCompleteness.Partial),
            result.State);
        Assert.Single(queries.Queries);
    }

    [Fact]
    public async Task RefreshFailure_KeepsTheSavedPageAndStops()
    {
        ScriptedGitHubQueryService queries = new(static query => query.IsRefresh
            ? throw new HttpRequestException("offline")
            : Page(Comments(1, 100)) with { CacheState = CacheState.Stale, IsRefreshInProgress = true });

        IssuePagedSection<GitHubIssueComment> result = await LoadCommentsAsync(queries);

        Assert.Equal(100, result.Items.Length);
        Assert.Equal(
            new IssueSectionState(
                CacheState.Stale,
                IsRefreshInProgress: true,
                ErrorMessage: RefreshError,
                Completeness: PagedDataCompleteness.Partial,
                LoadedItemCount: 100,
                LoadedPageCount: 1),
            result.State);
        Assert.Equal([false, true], queries.Queries.Select(static query => query.IsRefresh));
    }

    [Fact]
    public async Task Refresh_ReplacesTheSavedPageAndItsState()
    {
        ScriptedGitHubQueryService queries = new(static query => query.IsRefresh
            ? Page(Comments(2, 2))
            : Page(Comments(1, 2)) with { CacheState = CacheState.Stale, IsRefreshInProgress = true });
        List<(long[] Ids, IssueSectionState State)> published = [];

        IssuePagedSection<GitHubIssueComment> result =
            await new GitHubIssueQueryService(queries).GetAllIssueCommentsProgressivelyAsync(
                "token",
                "42",
                "octo",
                "app",
                17,
                (progress, _) =>
                {
                    published.Add((progress.Items.Select(static comment => comment.Id).ToArray(), progress.State));
                    Array.Clear(progress.Items);
                    return Task.CompletedTask;
                });

        IssueSectionState loading = new(
            CacheState.Fresh,
            Completeness: PagedDataCompleteness.Loading,
            LoadedItemCount: 2,
            LoadedPageCount: 1);
        Assert.Equal([2L, 3L], result.Items.Select(static comment => comment.Id));
        Assert.Equal(loading with { Completeness = PagedDataCompleteness.Complete }, result.State);
        Assert.Equal(3, published.Count);
        Assert.Equal([1L, 2L], published[0].Ids);
        Assert.Equal(loading with { CacheState = CacheState.Stale, IsRefreshInProgress = true }, published[0].State);
        Assert.Equal([2L, 3L], published[1].Ids);
        Assert.Equal(loading, published[1].State);
        Assert.Equal([2L, 3L], published[2].Ids);
        Assert.Equal(result.State, published[2].State);
    }

    [Fact]
    public async Task ErrorSavedWithTheLastPage_IsKept()
    {
        ScriptedGitHubQueryService queries = new(static _ =>
            Page(Comments(1, 1)) with { RefreshError = new HttpRequestException("offline") });

        IssuePagedSection<GitHubIssueComment> result = await LoadCommentsAsync(queries);

        Assert.Equal(RefreshError, result.State.ErrorMessage);
        Assert.Equal(CacheState.Fresh, result.State.CacheState);
        Assert.Equal(PagedDataCompleteness.Complete, result.State.Completeness);
    }

    [Fact]
    public async Task FullPageThatAddsNothing_EndsTheSectionAsPartial()
    {
        ScriptedGitHubQueryService queries = new(static _ => Page(Comments(1, 100)));

        IssuePagedSection<GitHubIssueComment> result = await LoadCommentsAsync(queries);

        Assert.Equal(100, result.Items.Length);
        Assert.Null(result.State.ErrorMessage);
        Assert.Equal(PagedDataCompleteness.Partial, result.State.Completeness);
        Assert.Equal(2, result.State.LoadedPageCount);
        Assert.Equal(2, queries.Queries.Count);
    }

    [Fact]
    public async Task Section_StopsAtFiveThousandItems()
    {
        ScriptedGitHubQueryService queries = new(static query =>
        {
            int page = int.Parse(query.RelativePath[(query.RelativePath.LastIndexOf('=') + 1)..]);
            return Page(Comments(((page - 1) * 100) + 1, 100));
        });

        IssuePagedSection<GitHubIssueComment> result = await LoadCommentsAsync(queries);

        Assert.Equal(5000, result.Items.Length);
        Assert.Equal(PagedDataCompleteness.ApiLimited, result.State.Completeness);
        Assert.Equal(50, result.State.LoadedPageCount);
        Assert.Equal(50, queries.Queries.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RejectedSignIn_IsPassedOn(bool duringRefresh)
    {
        ScriptedGitHubQueryService queries = new(query => query.IsRefresh == duringRefresh
            ? throw new GitHubAuthenticationException("rejected")
            : Page(Comments(1, 1)) with { CacheState = CacheState.Stale });

        await Assert.ThrowsAsync<GitHubAuthenticationException>(() => LoadCommentsAsync(queries));
    }

    [Fact]
    public async Task Metadata_UsesNamesWithoutIdsAndLeavesOutItemsWithNeither()
    {
        ScriptedGitHubQueryService queries = new(static query => query.ResultType == typeof(GitHubActor[])
            ? new ScriptedGitHubResponse(new GitHubActor[]
            {
                new() { Id = 1, Login = "one" },
                new() { Id = 1, Login = "same ID" },
                new() { Login = "two" },
                new() { Login = "two" },
                new() { Login = " " }
            })
            : query.ResultType == typeof(GitHubLabel[])
                ? new ScriptedGitHubResponse(new GitHubLabel[]
                {
                    new() { Id = 1, Name = "one" },
                    new() { Id = 1, Name = "same ID" },
                    new() { Name = "two" },
                    new() { Name = "two" },
                    new() { Name = string.Empty }
                })
                : new ScriptedGitHubResponse(new GitHubMilestone[]
                {
                    new() { Number = 1, Title = "one" },
                    new() { Number = 1, Title = "same number" },
                    new() { Number = 2, Title = "two" }
                }));

        IssueRepositoryMetadata metadata =
            await new GitHubIssueQueryService(queries).GetRepositoryMetadataAsync("token", "42", "octo", "app");

        Assert.Equal(["one", "two"], metadata.Assignees.Select(static actor => actor.Login));
        Assert.Equal(["one", "two"], metadata.Labels.Select(static label => label.Name));
        Assert.Equal(["one", "two"], metadata.Milestones.Select(static milestone => milestone.Title));
    }

    [Fact]
    public async Task Metadata_KeepsEachSectionsOwnState()
    {
        ScriptedGitHubQueryService queries = new(static query => query.ResultType == typeof(GitHubActor[])
            ? new ScriptedGitHubResponse(Array.Empty<GitHubActor>())
            : query.ResultType == typeof(GitHubLabel[])
                ? throw new HttpRequestException("offline")
                : new ScriptedGitHubResponse(new[] { new GitHubMilestone { Number = 1 } }));

        IssueRepositoryMetadata metadata =
            await new GitHubIssueQueryService(queries).GetRepositoryMetadataAsync("token", "42", "octo", "app");

        Assert.Equal((CacheState.Fresh, 0), (metadata.AssigneesState.CacheState, metadata.AssigneesState.LoadedItemCount));
        Assert.Equal((CacheState.Error, 0), (metadata.LabelsState.CacheState, metadata.LabelsState.LoadedItemCount));
        Assert.Equal((CacheState.Fresh, 1), (metadata.MilestonesState.CacheState, metadata.MilestonesState.LoadedItemCount));
    }

    [Fact]
    public async Task Detail_IsMissingWhenTheIssueCannotBeRead()
    {
        ScriptedGitHubQueryService queries = new(static query => query.ResultType == typeof(GitHubIssue)
            ? throw new HttpRequestException("offline")
            : EmptyPage(query));

        Assert.Null(await LoadDetailAsync(queries));
    }

    [Fact]
    public async Task Detail_KeepsTheIssueWhenASectionCannotFinish()
    {
        // Sections turn most failures into a state of their own. They pass a
        // rejected sign-in on, and the detail replaces that section instead.
        ScriptedGitHubQueryService queries = new(static query => query.ResultType == typeof(GitHubIssue)
            ? new ScriptedGitHubResponse(new GitHubIssue { Number = 17 }, CacheState.Stale, IsRefreshInProgress: true)
            : throw new GitHubAuthenticationException("rejected"));

        IssueDetailAggregate? detail = await LoadDetailAsync(queries);

        IssueSectionState failed = new(
            CacheState.Error,
            ErrorMessage: "Refresh failed.",
            Completeness: PagedDataCompleteness.Partial);
        Assert.NotNull(detail);
        Assert.Equal(17, detail.Issue.Number);
        Assert.Equal(new IssueSectionState(CacheState.Stale, IsRefreshInProgress: true), detail.IssueState);
        Assert.Empty(detail.Comments);
        Assert.Equal(failed, detail.CommentsState);
        Assert.Empty(detail.TimelineEvents);
        Assert.Equal(failed, detail.TimelineState);
    }

    [Fact]
    public async Task Detail_PassesCancellationOn()
    {
        ScriptedGitHubQueryService queries = new(EmptyPage);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => LoadDetailAsync(queries, new CancellationToken(canceled: true)));
    }

    [Fact]
    public async Task Prefetch_NeedsAnIssueButNotComments()
    {
        ScriptedGitHubQueryService withoutComments = new(static query => new ScriptedGitHubResponse(
            query.ResultType == typeof(GitHubIssue) ? new GitHubIssue { Number = 17 } : null));
        ScriptedGitHubQueryService withoutIssue = new(static _ => new ScriptedGitHubResponse(null));

        IssuePrefetchAggregate prefetch = await new GitHubIssueQueryService(withoutComments)
            .GetIssuePrefetchAsync("token", "42", "octo", "app", 17);
        InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new GitHubIssueQueryService(withoutIssue).GetIssuePrefetchAsync("token", "42", "octo", "app", 17));

        Assert.Equal(17, prefetch.Issue!.Number);
        Assert.Empty(prefetch.Comments);
        Assert.Equal("The issue prefetch returned no issue.", exception.Message);
    }

    private static Task<IssuePagedSection<GitHubIssueComment>> LoadCommentsAsync(ScriptedGitHubQueryService queries) =>
        new GitHubIssueQueryService(queries).GetAllIssueCommentsAsync("token", "42", "octo", "app", 17);

    private static Task<IssueDetailAggregate?> LoadDetailAsync(
        ScriptedGitHubQueryService queries,
        CancellationToken cancellationToken = default) =>
        new GitHubIssueQueryService(queries).GetIssueDetailAsync("token", "42", "octo", "app", 17, cancellationToken);

    private static GitHubIssueComment[] Comments(int firstId, int count) =>
        Enumerable.Range(firstId, count).Select(static id => new GitHubIssueComment { Id = id }).ToArray();

    private static ScriptedGitHubResponse Page(GitHubIssueComment[] comments) => new(comments);

    private static ScriptedGitHubResponse EmptyPage(RecordedGitHubQuery query) =>
        new(query.ResultType.IsArray
            ? Array.CreateInstance(query.ResultType.GetElementType()!, 0)
            : new GitHubIssue());
}
